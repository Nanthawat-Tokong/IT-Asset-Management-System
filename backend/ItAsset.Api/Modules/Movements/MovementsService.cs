using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Text;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Loans;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Movements;

/// <summary>Changes holder, place or status of an asset and records the movement in one transaction.</summary>
public sealed class MovementsService(AppDbContext db, StaffGuard guard, TimeProvider timeProvider, AssetsService assets)
{
    public async Task<AssetDetailDto> AssignAsync(Guid assetId, AssignAssetRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireAsync(ct);
        var asset = await LoadAsync(assetId, ct);
        ThrowFor(MovementChecks.ForAssign(asset));

        var holderId = request.HolderId!.Value;
        if (!await db.Users.AnyAsync(u => u.Id == holderId && u.IsActive, ct))
        {
            throw new ValidationFailedException("holderId", Messages.TargetNotFound);
        }

        db.AssetMovements.Add(NewMovement(timeProvider, asset, MovementType.Assign, actor.Id, request.Note, toHolderId: holderId));
        asset.HolderUserId = holderId;
        asset.Status = AssetStatus.InUse;
        await db.SaveChangesAsync(ct);
        return await assets.GetAsync(assetId, ct);
    }

    public async Task<AssetDetailDto> UnassignAsync(Guid assetId, UnassignAssetRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireAsync(ct);
        var asset = await LoadAsync(assetId, ct);
        // Same order as before: an asset without a holder is refused before the loan is looked up.
        ThrowFor(MovementChecks.ForUnassign(asset, onApprovedLoan: false));
        ThrowFor(MovementChecks.ForUnassign(asset, await IsOnApprovedLoanAsync(assetId, ct)));
        db.AssetMovements.Add(NewMovement(timeProvider, asset, MovementType.Unassign, actor.Id, request.Note, toHolderId: null));
        asset.HolderUserId = null;
        asset.Status = AssetStatus.Spare;
        await db.SaveChangesAsync(ct);
        return await assets.GetAsync(assetId, ct);
    }

    public async Task<AssetDetailDto> TransferAsync(Guid assetId, TransferAssetRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireAsync(ct);
        var asset = await LoadAsync(assetId, ct);
        if (asset.Status == AssetStatus.Repair)
        {
            throw new DomainException(Messages.InvalidAssetState);
        }

        // A target equal to the current value is not checked: the current one may have been deactivated since.
        if (request.ToLocationId is { } locationId && locationId != asset.LocationId
            && !await db.Locations.AnyAsync(l => l.Id == locationId && l.IsActive, ct))
        {
            throw new ValidationFailedException("toLocationId", Messages.TargetNotFound);
        }

        if (request.ToDepartmentId is { } departmentId && departmentId != asset.DepartmentId
            && !await db.Departments.AnyAsync(d => d.Id == departmentId && d.IsActive, ct))
        {
            throw new ValidationFailedException("toDepartmentId", Messages.TargetNotFound);
        }

        if (request.ToHolderId is { } holderId && holderId != asset.HolderUserId
            && !await db.Users.AnyAsync(u => u.Id == holderId && u.IsActive, ct))
        {
            throw new ValidationFailedException("toHolderId", Messages.TargetNotFound);
        }

        var newHolderId = request.ToHolderId ?? asset.HolderUserId;
        if (newHolderId is not null && asset.Status != AssetStatus.InUse)
        {
            // A spare asset has no holder.
            throw new DomainException(Messages.InvalidAssetState);
        }

        var newLocationId = request.ToLocationId ?? asset.LocationId;
        var newDepartmentId = request.ToDepartmentId ?? asset.DepartmentId;
        if (newLocationId == asset.LocationId && newDepartmentId == asset.DepartmentId && newHolderId == asset.HolderUserId)
        {
            throw new DomainException(Messages.NothingChanged);
        }

        if (newHolderId != asset.HolderUserId)
        {
            await RequireNoApprovedLoanAsync(assetId, ct);
        }

        var movement = NewMovement(timeProvider, asset, MovementType.Transfer, actor.Id, request.Note, newHolderId);
        movement.ToLocationId = newLocationId;
        movement.ToDepartmentId = newDepartmentId;
        db.AssetMovements.Add(movement);
        asset.LocationId = newLocationId;
        asset.DepartmentId = newDepartmentId;
        asset.HolderUserId = newHolderId;
        await db.SaveChangesAsync(ct);
        return await assets.GetAsync(assetId, ct);
    }

    /// <summary>A loan is closed only by its return, so the holder cannot be taken away from under it.</summary>
    private async Task RequireNoApprovedLoanAsync(Guid assetId, CancellationToken ct)
    {
        if (await IsOnApprovedLoanAsync(assetId, ct))
        {
            throw new DomainException(Messages.AssetOnLoan);
        }
    }

    private Task<bool> IsOnApprovedLoanAsync(Guid assetId, CancellationToken ct) =>
        db.LoanRequests.AnyAsync(l => l.AssetId == assetId && l.Status == LoanStatus.Approved, ct);

    /// <summary>The errors the single-asset actions have always returned for each problem.</summary>
    private static void ThrowFor(MovementProblem? problem)
    {
        switch (problem)
        {
            case null:
                return;
            case MovementProblem.Disposed:
                throw new DomainException(Messages.AssetDisposedLocked);
            case MovementProblem.OnLoan:
                throw new DomainException(Messages.AssetOnLoan);
            case MovementProblem.NothingChanged:
                throw new DomainException(Messages.NothingChanged);
            default:
                throw new DomainException(Messages.InvalidAssetState);
        }
    }

    public async Task<PagedResult<MovementDto>> ListAsync(Guid assetId, PageQuery page, CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        if (!await db.Assets.AnyAsync(a => a.Id == assetId, ct))
        {
            throw new NotFoundException();
        }

        var rows = await db.AssetMovements.AsNoTracking()
            .Where(m => m.AssetId == assetId)
            .OrderByDescending(m => m.PerformedAt).ThenByDescending(m => m.Id)
            .ToPagedResultAsync(page, ct);

        var userIds = rows.Items
            .SelectMany(m => new[] { m.FromHolderId, m.ToHolderId, m.PerformedBy })
            .OfType<Guid>().Distinct().ToList();
        var locationIds = rows.Items.SelectMany(m => new[] { m.FromLocationId, m.ToLocationId }).OfType<Guid>().Distinct().ToList();
        var departmentIds = rows.Items.SelectMany(m => new[] { m.FromDepartmentId, m.ToDepartmentId }).OfType<Guid>().Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        var locations = await db.Locations.AsNoTracking().Where(l => locationIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Name, ct);
        var departments = await db.Departments.AsNoTracking().Where(d => departmentIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Name, ct);

        static string? Name(Dictionary<Guid, string> names, Guid? id) => id is { } key && names.TryGetValue(key, out var name) ? name : null;

        var items = rows.Items.Select(m => new MovementDto(
            m.Id,
            m.Type,
            Name(users, m.FromHolderId),
            Name(users, m.ToHolderId),
            Name(locations, m.FromLocationId),
            Name(locations, m.ToLocationId),
            Name(departments, m.FromDepartmentId),
            Name(departments, m.ToDepartmentId),
            m.LoanRequestId,
            Name(users, m.PerformedBy) ?? "",
            m.PerformedAt,
            m.Note)).ToList();
        return new PagedResult<MovementDto>(items, rows.Page, rows.PageSize, rows.Total);
    }

    private async Task<Asset> LoadAsync(Guid assetId, CancellationToken ct)
    {
        var asset = await db.Assets.SingleOrDefaultAsync(a => a.Id == assetId, ct) ?? throw new NotFoundException();
        return asset.Status == AssetStatus.Disposed ? throw new DomainException(Messages.AssetDisposedLocked) : asset;
    }

    /// <summary>The "from" side is read from the asset as it is now; the caller then changes the asset.</summary>
    internal static AssetMovement NewMovement(
        TimeProvider timeProvider,
        Asset asset,
        MovementType type,
        Guid performedBy,
        string? note,
        Guid? toHolderId) => new()
    {
        AssetId = asset.Id,
        Type = type,
        FromHolderId = asset.HolderUserId,
        ToHolderId = toHolderId,
        FromLocationId = asset.LocationId,
        ToLocationId = asset.LocationId,
        FromDepartmentId = asset.DepartmentId,
        ToDepartmentId = asset.DepartmentId,
        PerformedBy = performedBy,
        PerformedAt = timeProvider.GetUtcNow(),
        Note = TextNormalize.TrimToNull(note),
    };
}
