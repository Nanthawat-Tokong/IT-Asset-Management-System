using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Loans;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Movements;

/// <summary>
/// Transfer, assign or unassign many assets at once. Every asset is judged on its own by the same rules as the
/// single-asset actions (<see cref="MovementChecks"/>); an asset that fails is skipped with its reason and the
/// rest go ahead. A preview changes nothing.
/// </summary>
public sealed class BulkMovementsService(AppDbContext db, StaffGuard guard)
{
    /// <summary>Where an asset ends up: what an operation changes.</summary>
    private sealed record State(Guid LocationId, Guid? DepartmentId, Guid? HolderId, AssetStatus Status)
    {
        public static State Of(Asset asset) => new(asset.LocationId, asset.DepartmentId, asset.HolderUserId, asset.Status);
    }

    /// <summary>One bulk action: its rule and the state it moves a passing asset to.</summary>
    private sealed record Operation(
        MovementType Type,
        Func<Asset, bool, MovementProblem?> Check,
        Func<Asset, State> Next,
        IReadOnlyList<Guid> AssetIds,
        string? Note);

    public async Task<BulkResult> PreviewTransferAsync(BulkTransferRequest request, CancellationToken ct) =>
        await PreviewAsync(await TransferAsync(request, ct), ct);

    public async Task<BulkResult> PreviewAssignAsync(BulkAssignRequest request, CancellationToken ct) =>
        await PreviewAsync(await AssignAsync(request, ct), ct);

    public async Task<BulkResult> PreviewUnassignAsync(BulkUnassignRequest request, CancellationToken ct) =>
        await PreviewAsync(await UnassignAsync(request, ct), ct);

    private async Task<Operation> TransferAsync(BulkTransferRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        if (request.ToLocationId is { } locationId && !await db.Locations.AnyAsync(l => l.Id == locationId && l.IsActive, ct))
        {
            throw new ValidationFailedException("toLocationId", Messages.TargetNotFound);
        }

        if (request.ToDepartmentId is { } departmentId && !await db.Departments.AnyAsync(d => d.Id == departmentId && d.IsActive, ct))
        {
            throw new ValidationFailedException("toDepartmentId", Messages.TargetNotFound);
        }

        State Next(Asset a) => State.Of(a) with
        {
            LocationId = request.ToLocationId ?? a.LocationId,
            DepartmentId = request.ToDepartmentId ?? a.DepartmentId,
        };

        return new Operation(
            MovementType.Transfer,
            (a, _) => MovementChecks.ForPlaceTransfer(a, Next(a).LocationId, Next(a).DepartmentId),
            Next,
            Distinct(request.AssetIds),
            request.Note);
    }

    private async Task<Operation> AssignAsync(BulkAssignRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        var holderId = request.HolderId!.Value;
        if (!await db.Users.AnyAsync(u => u.Id == holderId && u.IsActive, ct))
        {
            throw new ValidationFailedException("holderId", Messages.TargetNotFound);
        }

        return new Operation(
            MovementType.Assign,
            (a, _) => MovementChecks.ForAssign(a),
            a => State.Of(a) with { HolderId = holderId, Status = AssetStatus.InUse },
            Distinct(request.AssetIds),
            request.Note);
    }

    private async Task<Operation> UnassignAsync(BulkUnassignRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        return new Operation(
            MovementType.Unassign,
            MovementChecks.ForUnassign,
            a => State.Of(a) with { HolderId = null, Status = AssetStatus.Spare },
            Distinct(request.AssetIds),
            request.Note);
    }

    /// <summary>Duplicates removed, first occurrence kept, so results follow the order the caller sent.</summary>
    private static List<Guid> Distinct(IReadOnlyList<Guid>? ids) => (ids ?? []).Distinct().ToList();

    private async Task<BulkResult> PreviewAsync(Operation operation, CancellationToken ct)
    {
        var ids = operation.AssetIds;
        var assets = await db.Assets.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        var onLoan = await LoanedAsync(ids, ct);
        var names = await NamesAsync(assets.Values.SelectMany(a => new[] { State.Of(a), operation.Next(a) }), ct);

        var items = ids.Select(id =>
        {
            if (!assets.TryGetValue(id, out var asset))
            {
                return NotFound(id);
            }

            var problem = operation.Check(asset, onLoan.Contains(id));
            return Item(asset, problem, names.Place(State.Of(asset)), problem is null ? names.Place(operation.Next(asset)) : null);
        }).ToList();
        return Result(items);
    }

    private async Task<HashSet<Guid>> LoanedAsync(IReadOnlyList<Guid> ids, CancellationToken ct) =>
        (await db.LoanRequests.AsNoTracking()
            .Where(l => l.AssetId != null && ids.Contains(l.AssetId.Value) && l.Status == LoanStatus.Approved)
            .Select(l => l.AssetId!.Value)
            .ToListAsync(ct)).ToHashSet();

    private static BulkItemResult NotFound(Guid id) => new(id, null, null, false, Messages.BulkAssetNotFound, null, null);

    private static BulkItemResult Item(Asset asset, MovementProblem? problem, BulkPlace from, BulkPlace? to) => new(
        asset.Id,
        asset.AssetCode,
        $"{asset.Brand} {asset.Model}",
        problem is null,
        problem is { } p ? MovementChecks.ToBulkReason(p, asset.Status) : null,
        from,
        to);

    private static BulkResult Result(List<BulkItemResult> items) =>
        new(items, items.Count(i => i.Ok), items.Count(i => !i.Ok));

    /// <summary>Names of every place, department and person the states mention, read in three queries.</summary>
    private sealed class Names(Dictionary<Guid, string> locations, Dictionary<Guid, string> departments, Dictionary<Guid, string> users)
    {
        public BulkPlace Place(State state) => new(
            locations.GetValueOrDefault(state.LocationId, ""),
            state.DepartmentId is { } d ? departments.GetValueOrDefault(d) : null,
            state.HolderId is { } h ? users.GetValueOrDefault(h) : null,
            state.Status);
    }

    private async Task<Names> NamesAsync(IEnumerable<State> states, CancellationToken ct)
    {
        var all = states.ToList();
        var locationIds = all.Select(s => s.LocationId).Distinct().ToList();
        var departmentIds = all.Select(s => s.DepartmentId).OfType<Guid>().Distinct().ToList();
        var userIds = all.Select(s => s.HolderId).OfType<Guid>().Distinct().ToList();
        return new Names(
            await db.Locations.AsNoTracking().Where(l => locationIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Name, ct),
            await db.Departments.AsNoTracking().Where(d => departmentIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Name, ct),
            await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct));
    }
}
