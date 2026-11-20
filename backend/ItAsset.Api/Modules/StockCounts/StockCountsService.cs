using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Security;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Time;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Assets.Qr;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.StockCounts;

/// <summary>Stock-take rounds: open, scan, close. Every action re-checks the caller's rights in the database.</summary>
public sealed class StockCountsService(
    AppDbContext db,
    StaffGuard guard,
    TimeProvider timeProvider,
    IAuditWriter audit,
    ILicenseKeyProtector licenseKeys)
{
    public async Task<StockCountDto> OpenAsync(OpenStockCountRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.StockCounts.AnyAsync(s => s.Status == StockCountStatus.Open, ct))
        {
            throw new DomainException(Messages.StockCountAlreadyOpen);
        }

        var now = timeProvider.GetUtcNow();
        var count = new StockCount
        {
            Name = request.Name!.Trim(),
            FiscalYear = GovAssetNumber.FiscalYearBe(BangkokTime.Today(timeProvider)),
            Status = StockCountStatus.Open,
            OpenedBy = actor.Id,
            OpenedAt = now,
        };
        db.StockCounts.Add(count);
        // Wait for any disposal in flight (it holds NO KEY UPDATE) and keep new ones out until this round is
        // committed, so a disposed asset is never snapshotted and a later disposal sees this round to clean up.
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM assets WHERE status <> 'DISPOSED' FOR SHARE", ct);
        var assets = await db.Assets.AsNoTracking()
            .Where(a => a.Status != AssetStatus.Disposed)
            .Select(a => new { a.Id, a.LocationId })
            .ToListAsync(ct);
        db.StockCountItems.AddRange(assets.Select(a => new StockCountItem
        {
            StockCountId = count.Id,
            AssetId = a.Id,
            ExpectedLocationId = a.LocationId,
            Result = StockCountResult.Pending,
        }));
        // A second open round is also refused by the unique index, which decides a simultaneous race.
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetCoreAsync(count.Id, ct);
    }

    public async Task<StockCountDto> CloseAsync(Guid id, CancellationToken ct)
    {
        var actor = await guard.RequireAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var now = timeProvider.GetUtcNow();
        // The status flip is the lock: a second close (or a scan racing it) sees a closed round.
        var closed = await db.StockCounts
            .Where(s => s.Id == id && s.Status == StockCountStatus.Open)
            .ExecuteUpdateAsync(s => s
                .SetProperty(c => c.Status, StockCountStatus.Closed)
                .SetProperty(c => c.ClosedAt, now)
                .SetProperty(c => c.UpdatedAt, now)
                .SetProperty(c => c.UpdatedBy, actor.Id), ct);
        if (closed == 0)
        {
            throw await db.StockCounts.AnyAsync(s => s.Id == id, ct)
                ? new DomainException(Messages.StockCountClosed)
                : new NotFoundException();
        }

        // Bulk updates skip the audit interceptor, so every change is audited by hand in the same transaction.
        // The pending rows are locked first, so a scan that overlaps this close either finished before (and is no
        // longer pending) or waits and then finds the round closed: the audit lists exactly what was stored.
        var pendingIds = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM stock_count_items WHERE stock_count_id = {id} AND result = 'PENDING' FOR UPDATE")
            .ToListAsync(ct);
        await db.StockCountItems
            .Where(i => i.StockCountId == id && i.Result == StockCountResult.Pending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(i => i.Result, StockCountResult.Missing)
                .SetProperty(i => i.UpdatedAt, now)
                .SetProperty(i => i.UpdatedBy, actor.Id), ct);
        audit.Add(AuditAction.Update, nameof(StockCount), id.ToString(),
            new { status = "OPEN" }, new { status = "CLOSED", closedAt = now, missing = pendingIds.Count });
        foreach (var itemId in pendingIds)
        {
            audit.Add(AuditAction.Update, nameof(StockCountItem), itemId.ToString(),
                new { result = "PENDING" }, new { result = "MISSING" });
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetCoreAsync(id, ct);
    }

    public async Task<PagedResult<StockCountDto>> ListAsync(PageQuery page, CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        return await Project(db.StockCounts.AsNoTracking()
                .OrderByDescending(s => s.OpenedAt).ThenByDescending(s => s.Id))
            .ToPagedResultAsync(page, ct);
    }

    public async Task<StockCountDto> GetAsync(Guid id, CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        return await GetCoreAsync(id, ct);
    }

    public async Task<ScanResultDto> ScanAsync(Guid countId, ScanRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireAsync(ct);
        var count = await db.StockCounts.AsNoTracking().SingleOrDefaultAsync(s => s.Id == countId, ct)
            ?? throw new NotFoundException();
        if (count.Status != StockCountStatus.Open)
        {
            throw new DomainException(Messages.StockCountClosed);
        }

        var locationId = request.LocationId!.Value;
        if (!await db.Locations.AnyAsync(l => l.Id == locationId && l.IsActive, ct))
        {
            throw new ValidationFailedException("locationId", Messages.TargetNotFound);
        }

        var text = request.Text!.Trim();
        // The scanned text is kept (and returned) only after any license key in it is masked.
        var raw = LicenseKeyText.Redact(text)!;
        var asset = await FindAssetAsync(text, raw, ct);
        if (asset is null)
        {
            return new ScanResultDto(ScanOutcome.NotFound, null, null, null, raw);
        }

        // The asset's own key is masked wherever it appears, labelled or not.
        var knownKey = asset.LicenseKeyEncrypted is { } encrypted ? licenseKeys.Unprotect(asset.Id, encrypted) : asset.LicenseKey;
        raw = LicenseKeyText.Redact(text, knownKey)!;
        var name = $"{asset.Brand} {asset.Model}".Trim();
        var item = await db.StockCountItems.AsNoTracking()
            .Where(i => i.StockCountId == countId && i.AssetId == asset.Id)
            .Select(i => new { i.Id, i.ExpectedLocationId })
            .SingleOrDefaultAsync(ct);
        if (item is null)
        {
            return new ScanResultDto(ScanOutcome.NotInCount, asset.Id, asset.AssetCode, name, raw);
        }

        var result = item.ExpectedLocationId == locationId ? StockCountResult.Found : StockCountResult.Misplaced;
        var now = timeProvider.GetUtcNow();
        // A phone's clock is not trusted beyond the round itself: never later than now, never before it opened.
        var scannedAt = request.ScannedAt is { } at ? (at > now ? now : at < count.OpenedAt ? count.OpenedAt : at) : now;
        // The change and its audit entry are saved together or not at all.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Only a still-pending item can be scanned; a second (or racing) scan changes nothing.
        var updated = await db.StockCountItems
            .Where(i => i.Id == item.Id && i.Result == StockCountResult.Pending
                && db.StockCounts.Any(s => s.Id == countId && s.Status == StockCountStatus.Open))
            .ExecuteUpdateAsync(s => s
                .SetProperty(i => i.Result, result)
                .SetProperty(i => i.FoundLocationId, locationId)
                .SetProperty(i => i.ScannedBy, actor.Id)
                .SetProperty(i => i.ScannedAt, scannedAt)
                .SetProperty(i => i.RawScan, raw)
                .SetProperty(i => i.UpdatedAt, now)
                .SetProperty(i => i.UpdatedBy, actor.Id), ct);
        if (updated > 0)
        {
            audit.Add(AuditAction.Update, nameof(StockCountItem), item.Id.ToString(),
                new { result = "PENDING" }, new { result = UpperSnake.Name(result), foundLocationId = locationId });
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
        var outcome = updated == 0
            ? ScanOutcome.AlreadyScanned
            : result == StockCountResult.Found ? ScanOutcome.Found : ScanOutcome.Misplaced;
        return new ScanResultDto(outcome, asset.Id, asset.AssetCode, name, raw);
    }

    public async Task<PagedResult<StockCountItemDto>> ListItemsAsync(Guid countId, string? result, PageQuery page, CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        if (!await db.StockCounts.AnyAsync(s => s.Id == countId, ct))
        {
            throw new NotFoundException();
        }

        var query = db.StockCountItems.AsNoTracking().Where(i => i.StockCountId == countId);
        if (!string.IsNullOrWhiteSpace(result))
        {
            if (!UpperSnake.TryParse<StockCountResult>(result, out var parsed))
            {
                throw new ValidationFailedException("result", "ผลตรวจนับไม่ถูกต้อง");
            }

            query = query.Where(i => i.Result == parsed);
        }

        return await query
            .OrderBy(i => i.Asset.AssetCode)
            .Select(i => new StockCountItemDto(
                i.AssetId,
                i.Asset.AssetCode,
                i.Asset.Brand,
                i.Asset.Model,
                i.Asset.SerialNumber,
                i.ExpectedLocationId,
                db.Locations.Where(l => l.Id == i.ExpectedLocationId).Select(l => l.Name).First(),
                i.Result,
                i.FoundLocationId,
                db.Locations.Where(l => l.Id == i.FoundLocationId).Select(l => l.Name).FirstOrDefault(),
                i.ScannedAt))
            .ToPagedResultAsync(page, ct);
    }

    /// <summary>System label (URL or code), then Serial number, then the raw text stored when the asset was registered.</summary>
    private async Task<Asset?> FindAssetAsync(string text, string raw, CancellationToken ct)
    {
        var parsed = QrTextParser.Parse(text);
        if (parsed.SystemAssetCode is { } code)
        {
            var byCode = await db.Assets.AsNoTracking().FirstOrDefaultAsync(a => a.AssetCode == code, ct);
            if (byCode is not null)
            {
                return byCode;
            }
        }

        if (AssetsService.NormalizeSerial(parsed.SerialNumber) is { } serial)
        {
            var bySerial = await db.Assets.AsNoTracking().FirstOrDefaultAsync(a => a.SerialNumber == serial, ct);
            if (bySerial is not null)
            {
                return bySerial;
            }
        }

        return await db.Assets.AsNoTracking().FirstOrDefaultAsync(a => a.QrRaw == raw, ct);
    }

    internal async Task<StockCountDto> GetCoreAsync(Guid id, CancellationToken ct) =>
        await Project(db.StockCounts.AsNoTracking().Where(s => s.Id == id)).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException();

    private IQueryable<StockCountDto> Project(IQueryable<StockCount> query) =>
        query.Select(s => new StockCountDto(
            s.Id,
            s.Name,
            s.FiscalYear,
            s.Status,
            s.OpenedBy,
            s.OpenedAt,
            s.ClosedAt,
            db.StockCountItems.Count(i => i.StockCountId == s.Id),
            db.StockCountItems.Count(i => i.StockCountId == s.Id && i.Result == StockCountResult.Pending),
            db.StockCountItems.Count(i => i.StockCountId == s.Id && i.Result == StockCountResult.Found),
            db.StockCountItems.Count(i => i.StockCountId == s.Id && i.Result == StockCountResult.Misplaced),
            db.StockCountItems.Count(i => i.StockCountId == s.Id && i.Result == StockCountResult.Missing)));
}
