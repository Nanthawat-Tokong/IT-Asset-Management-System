using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Time;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Depreciation;
using ItAsset.Api.Modules.Loans;
using ItAsset.Api.Modules.Maintenance;
using ItAsset.Api.Modules.StockCounts;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Disposals;

public sealed record DisposeAssetRequest(
    DisposalMethod? Method,
    string? Reason,
    string? ApprovalDocNo,
    DateOnly? DisposedAt,
    decimal? Proceeds);

public sealed record DisposalDto(
    Guid AssetId,
    DisposalMethod Method,
    string Reason,
    string ApprovalDocNo,
    DateOnly DisposedAt,
    decimal? BookValueAtDisposal,
    decimal? Proceeds);

/// <summary>Ends an asset's life in one transaction: closes open work, clears the holder and locks the asset.</summary>
public sealed class DisposalService(AppDbContext db, StaffGuard guard, TimeProvider timeProvider, AssetsService assets, IAuditWriter auditWriter)
{
    private static readonly MaintenanceStatus[] OpenStatuses =
        [MaintenanceStatus.Open, MaintenanceStatus.InProgress, MaintenanceStatus.SentToVendor];

    public async Task<AssetDetailDto> DisposeAsync(Guid assetId, DisposeAssetRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireAsync(ct);
        var disposedAt = request.DisposedAt!.Value;
        if (disposedAt > BangkokTime.Today(timeProvider))
        {
            throw new ValidationFailedException("disposedAt", Messages.DisposalDateInFuture);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM assets WHERE id = {assetId} FOR NO KEY UPDATE", ct);
        var asset = await db.Assets.Include(a => a.Category).SingleOrDefaultAsync(a => a.Id == assetId, ct)
            ?? throw new NotFoundException();
        if (asset.Status == AssetStatus.Disposed)
        {
            throw new DomainException(Messages.AssetDisposedLocked);
        }

        if (asset.PurchaseDate is { } purchased && disposedAt < purchased)
        {
            throw new ValidationFailedException("disposedAt", Messages.DisposalDateBeforePurchase);
        }

        decimal? bookValue = null;
        if (asset.PurchasePrice is { } price)
        {
            var rows = await db.DepreciationRows.AsNoTracking().Where(r => r.AssetId == assetId).OrderBy(r => r.FiscalYear).ToListAsync(ct);
            var accumulated = DepreciationService.AccumulatedAt(rows, asset.Category.UsefulLifeYears, price, disposedAt);
            bookValue = Math.Max(price - accumulated, Math.Min(price, 1m));
        }

        var openRecords = await db.MaintenanceRecords.Where(m => m.AssetId == assetId && OpenStatuses.Contains(m.Status)).ToListAsync(ct);
        foreach (var record in openRecords)
        {
            record.Status = MaintenanceStatus.Cancelled;
        }

        var openLoans = await db.LoanRequests.Where(l => l.AssetId == assetId && l.Status == LoanStatus.Approved).ToListAsync(ct);
        foreach (var loan in openLoans)
        {
            loan.Status = LoanStatus.Cancelled;
            loan.DecisionNote = Messages.LoanClosedByDisposal;
            loan.HandoverToId = null; // an offer to hand it on goes too
        }

        // A disposed asset cannot be counted: drop it from an open round unless it was already scanned.
        // One conditional DELETE, so a scan landing at the same moment is either kept or removed whole.
        var droppedIds = await db.StockCountItems.AsNoTracking()
            .Where(i => i.AssetId == assetId && i.Result == StockCountResult.Pending
                && db.StockCounts.Any(s => s.Id == i.StockCountId && s.Status == StockCountStatus.Open))
            .Select(i => i.Id)
            .ToListAsync(ct);
        var dropped = await db.StockCountItems
            .Where(i => droppedIds.Contains(i.Id) && i.Result == StockCountResult.Pending)
            .ExecuteDeleteAsync(ct);
        if (dropped > 0)
        {
            // Bulk deletes skip the audit interceptor, so the removal is recorded by hand.
            foreach (var itemId in droppedIds)
            {
                auditWriter.Add(AuditAction.Delete, nameof(StockCountItem), itemId.ToString(),
                    new { assetId, result = "PENDING" }, null);
            }
        }

        db.Disposals.Add(new Disposal
        {
            AssetId = assetId,
            Method = request.Method!.Value,
            Reason = request.Reason!.Trim(),
            ApprovalDocNo = request.ApprovalDocNo!.Trim(),
            DisposedAt = disposedAt,
            BookValueAtDisposal = bookValue,
            Proceeds = request.Proceeds,
            PerformedBy = actor.Id,
        });
        asset.HolderUserId = null;
        asset.StatusBeforeRepair = null;
        asset.Status = AssetStatus.Disposed;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await assets.GetAsync(assetId, ct);
    }

    public async Task<DisposalDto> GetAsync(Guid assetId, CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        return await db.Disposals.AsNoTracking().Where(d => d.AssetId == assetId)
            .Select(d => new DisposalDto(d.AssetId, d.Method, d.Reason, d.ApprovalDocNo, d.DisposedAt, d.BookValueAtDisposal, d.Proceeds))
            .SingleOrDefaultAsync(ct) ?? throw new NotFoundException();
    }
}
