using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Text;
using ItAsset.Api.Modules.Assets;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Movements;

/// <summary>Changes holder, place or status of an asset and records the movement in one transaction.</summary>
public sealed class MovementsService(AppDbContext db, StaffGuard guard, TimeProvider timeProvider, AssetsService assets)
{
    public async Task<AssetDetailDto> AssignAsync(Guid assetId, AssignAssetRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireAsync(ct);
        var asset = await LoadAsync(assetId, ct);
        if (asset.Status != AssetStatus.Spare || asset.HolderUserId is not null)
        {
            throw new DomainException(Messages.InvalidAssetState);
        }

        var holderId = request.HolderId!.Value;
        if (!await db.Users.AnyAsync(u => u.Id == holderId && u.IsActive, ct))
        {
            throw new ValidationFailedException("holderId", Messages.HolderRequired);
        }

        db.AssetMovements.Add(NewMovement(asset, MovementType.Assign, actor.Id, request.Note, toHolderId: holderId));
        asset.HolderUserId = holderId;
        asset.Status = AssetStatus.InUse;
        await db.SaveChangesAsync(ct);
        return await assets.GetAsync(assetId, ct);
    }

    public async Task<AssetDetailDto> UnassignAsync(Guid assetId, UnassignAssetRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireAsync(ct);
        var asset = await LoadAsync(assetId, ct);
        if (asset.Status != AssetStatus.InUse || asset.HolderUserId is null)
        {
            throw new DomainException(Messages.InvalidAssetState);
        }

        db.AssetMovements.Add(NewMovement(asset, MovementType.Unassign, actor.Id, request.Note, toHolderId: null));
        asset.HolderUserId = null;
        asset.Status = AssetStatus.Spare;
        await db.SaveChangesAsync(ct);
        return await assets.GetAsync(assetId, ct);
    }

    private async Task<Asset> LoadAsync(Guid assetId, CancellationToken ct)
    {
        var asset = await db.Assets.SingleOrDefaultAsync(a => a.Id == assetId, ct) ?? throw new NotFoundException();
        return asset.Status == AssetStatus.Disposed ? throw new DomainException(Messages.AssetDisposedLocked) : asset;
    }

    /// <summary>The "from" side is read from the asset as it is now; the caller then changes the asset.</summary>
    private AssetMovement NewMovement(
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
