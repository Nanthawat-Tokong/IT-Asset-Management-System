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
/// rest go ahead. A preview changes nothing. Execute judges every asset again and saves each one on its own, so
/// a failure never leaves an asset half-changed and the audit interceptor writes rows per asset.
/// </summary>
public sealed class BulkMovementsService(
    AppDbContext db,
    StaffGuard guard,
    TimeProvider timeProvider,
    IHostApplicationLifetime lifetime,
    ILogger<BulkMovementsService> logger)
{
    /// <summary>Where an asset is: what an operation changes.</summary>
    private sealed record State(Guid LocationId, Guid? DepartmentId, Guid? HolderId, AssetStatus Status)
    {
        public static State Of(Asset asset) => new(asset.LocationId, asset.DepartmentId, asset.HolderUserId, asset.Status);
    }

    /// <summary>One bulk action: its rule and the state it moves a passing asset to.</summary>
    private sealed record Operation(
        Guid ActorId,
        MovementType Type,
        Func<Asset, bool, MovementProblem?> Check,
        Func<Asset, State> Next,
        IReadOnlyList<Guid> AssetIds,
        string? Note);

    /// <summary>What happened to one asset, before its places are turned into names.</summary>
    private sealed record Outcome(Guid AssetId, Asset? Asset, string? Reason, State? From, State? To);

    public async Task<BulkResult> PreviewTransferAsync(BulkTransferRequest request, CancellationToken ct) =>
        await PreviewAsync(await TransferAsync(request, ct), ct);

    public async Task<BulkResult> PreviewAssignAsync(BulkAssignRequest request, CancellationToken ct) =>
        await PreviewAsync(await AssignAsync(request, ct), ct);

    public async Task<BulkResult> PreviewUnassignAsync(BulkUnassignRequest request, CancellationToken ct) =>
        await PreviewAsync(await UnassignAsync(request, ct), ct);

    // Execute ignores the request's token on purpose: once confirmed, a batch runs to the end even if the browser
    // closes or the connection drops, so the result never depends on the client. Only shutting the server down stops it.
    public async Task<BulkResult> ExecuteTransferAsync(BulkTransferRequest request, CancellationToken _) =>
        await ExecuteAsync(await TransferAsync(request, Stopping), Stopping);

    public async Task<BulkResult> ExecuteAssignAsync(BulkAssignRequest request, CancellationToken _) =>
        await ExecuteAsync(await AssignAsync(request, Stopping), Stopping);

    public async Task<BulkResult> ExecuteUnassignAsync(BulkUnassignRequest request, CancellationToken _) =>
        await ExecuteAsync(await UnassignAsync(request, Stopping), Stopping);

    private CancellationToken Stopping => lifetime.ApplicationStopping;

    private async Task<Operation> TransferAsync(BulkTransferRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireAsync(ct);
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
            actor.Id,
            MovementType.Transfer,
            (a, _) => MovementChecks.ForPlaceTransfer(a, Next(a).LocationId, Next(a).DepartmentId),
            Next,
            Distinct(request.AssetIds),
            request.Note);
    }

    private async Task<Operation> AssignAsync(BulkAssignRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireAsync(ct);
        var holderId = request.HolderId!.Value;
        if (!await db.Users.AnyAsync(u => u.Id == holderId && u.IsActive, ct))
        {
            throw new ValidationFailedException("holderId", Messages.TargetNotFound);
        }

        return new Operation(
            actor.Id,
            MovementType.Assign,
            (a, _) => MovementChecks.ForAssign(a),
            a => State.Of(a) with { HolderId = holderId, Status = AssetStatus.InUse },
            Distinct(request.AssetIds),
            request.Note);
    }

    private async Task<Operation> UnassignAsync(BulkUnassignRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireAsync(ct);
        return new Operation(
            actor.Id,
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
        var onLoan = (await db.LoanRequests.AsNoTracking()
            .Where(l => l.AssetId != null && ids.Contains(l.AssetId.Value) && l.Status == LoanStatus.Approved)
            .Select(l => l.AssetId!.Value)
            .ToListAsync(ct)).ToHashSet();

        var outcomes = ids.Select(id => assets.TryGetValue(id, out var asset)
            ? Judge(operation, asset, onLoan.Contains(id))
            : new Outcome(id, null, Messages.BulkAssetNotFound, null, null)).ToList();
        return await ResultAsync(outcomes, ct);
    }

    private async Task<BulkResult> ExecuteAsync(Operation operation, CancellationToken ct)
    {
        var outcomes = new List<Outcome>();
        foreach (var id in operation.AssetIds)
        {
            Outcome? judged = null;
            try
            {
                var asset = await db.Assets.SingleOrDefaultAsync(a => a.Id == id, ct);
                if (asset is null)
                {
                    outcomes.Add(new Outcome(id, null, Messages.BulkAssetNotFound, null, null));
                    continue;
                }

                var onLoan = await db.LoanRequests.AnyAsync(l => l.AssetId == id && l.Status == LoanStatus.Approved, ct);
                judged = Judge(operation, asset, onLoan);
                if (judged.To is { } next)
                {
                    var movement = MovementsService.NewMovement(timeProvider, asset, operation.Type, operation.ActorId, operation.Note, next.HolderId);
                    movement.ToLocationId = next.LocationId;
                    movement.ToDepartmentId = next.DepartmentId;
                    db.AssetMovements.Add(movement);
                    asset.LocationId = next.LocationId;
                    asset.DepartmentId = next.DepartmentId;
                    asset.HolderUserId = next.HolderId;
                    asset.Status = next.Status;
                    await db.SaveChangesAsync(ct);
                }

                outcomes.Add(judged);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Someone else changed this asset after it was read: leave it to them and carry on with the rest.
                outcomes.Add(judged! with { Reason = Messages.ConcurrencyConflict, To = null });
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Earlier assets are already saved, so failing the whole request would hide what was done.
                // This asset is left as it was (its save rolled back) and the rest go ahead.
                logger.LogError(ex, "Bulk {Type} could not save asset {AssetId}; skipped", operation.Type, id);
                outcomes.Add(new Outcome(id, judged?.Asset, Messages.BulkItemFailed, judged?.From, null));
            }
            finally
            {
                // Nothing of a skipped or failed asset may ride along with the next asset's save.
                db.ChangeTracker.Clear();
            }
        }

        return await ResultAsync(outcomes, ct);
    }

    private static Outcome Judge(Operation operation, Asset asset, bool onLoan)
    {
        var problem = operation.Check(asset, onLoan);
        return problem is { } p
            ? new Outcome(asset.Id, asset, MovementChecks.ToBulkReason(p, asset.Status), State.Of(asset), null)
            : new Outcome(asset.Id, asset, null, State.Of(asset), operation.Next(asset));
    }

    private async Task<BulkResult> ResultAsync(List<Outcome> outcomes, CancellationToken ct)
    {
        var states = outcomes.SelectMany(o => new[] { o.From, o.To }).OfType<State>().ToList();
        var locationIds = states.Select(s => s.LocationId).Distinct().ToList();
        var departmentIds = states.Select(s => s.DepartmentId).OfType<Guid>().Distinct().ToList();
        var userIds = states.Select(s => s.HolderId).OfType<Guid>().Distinct().ToList();
        var locations = await db.Locations.AsNoTracking().Where(l => locationIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Name, ct);
        var departments = await db.Departments.AsNoTracking().Where(d => departmentIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Name, ct);
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        BulkPlace? Place(State? state) => state is null ? null : new BulkPlace(
            locations.GetValueOrDefault(state.LocationId, ""),
            state.DepartmentId is { } d ? departments.GetValueOrDefault(d) : null,
            state.HolderId is { } h ? users.GetValueOrDefault(h) : null,
            state.Status);

        var items = outcomes.Select(o => new BulkItemResult(
            o.AssetId,
            o.Asset?.AssetCode,
            o.Asset is { } a ? $"{a.Brand} {a.Model}" : null,
            o.Reason is null,
            o.Reason,
            Place(o.From),
            Place(o.To))).ToList();
        return new BulkResult(items, items.Count(i => i.Ok), items.Count(i => !i.Ok));
    }
}
