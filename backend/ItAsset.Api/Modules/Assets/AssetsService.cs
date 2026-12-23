using System.Linq.Expressions;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Security;
using ItAsset.Api.Infrastructure.Text;
using ItAsset.Api.Infrastructure.Time;
using ItAsset.Api.Modules.Assets.Qr;
using ItAsset.Api.Modules.Movements;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ItAsset.Api.Modules.Assets;

public sealed class AssetsService(
    AppDbContext db,
    AssetCodeGenerator codes,
    TimeProvider timeProvider,
    ILicenseKeyProtector licenseKeys,
    IOptions<LicenseKeyOptions> licenseKeyOptions,
    IAuditWriter audit,
    ICurrentUser currentUser)
{
    private const string ReferenceNotFound = "ไม่พบข้อมูลที่เลือกหรือถูกปิดใช้งาน";

    public static readonly Expression<Func<Asset, AssetListItemDto>> ToListItem = a => new AssetListItemDto(
        a.Id,
        a.AssetCode,
        a.GovAssetNo,
        a.Category.Name,
        a.Brand,
        a.Model,
        a.SerialNumber,
        a.Status,
        a.Location.Name,
        a.Department != null ? a.Department.Name : null,
        a.Holder != null ? a.Holder.FullName : null,
        a.WarrantyEnd);

    private static readonly Expression<Func<Asset, AssetDetailDto>> ToDetail = a => new AssetDetailDto(
        a.Id,
        a.AssetCode,
        a.GovAssetNo,
        a.CategoryId,
        a.Category.Name,
        a.Category.Kind,
        a.Brand,
        a.Model,
        a.Spec,
        a.SerialNumber,
        a.PurchaseDate,
        a.PurchasePrice,
        a.VendorId,
        a.Vendor != null ? a.Vendor.Name : null,
        a.Vendor != null ? a.Vendor.ServiceDeskPhone : null,
        a.ContractId,
        a.Contract != null ? a.Contract.ContractNo : null,
        a.WarrantyStart,
        a.WarrantyEnd,
        a.LicenseKeyEncrypted != null || a.LicenseKey != null,
        a.LicenseExpiry,
        a.LocationId,
        a.Location.Name,
        a.DepartmentId,
        a.Department != null ? a.Department.Name : null,
        a.HolderUserId,
        a.Holder != null ? a.Holder.FullName : null,
        a.Status,
        a.NextMaintenanceDate,
        a.QrRaw,
        a.Notes,
        a.RowVersion,
        a.CreatedAt,
        a.UpdatedAt);

    /// <summary>The stored form of a serial number: trimmed, upper case, blank becomes null.</summary>
    public static string? NormalizeSerial(string? serial) =>
        TextNormalize.TrimToNull(serial)?.ToUpperInvariant();

    public Task<PagedResult<AssetListItemDto>> ListAsync(AssetListQuery filter, PageQuery page, CancellationToken ct) =>
        filter.Apply(db.Assets.AsNoTracking()).Select(ToListItem).ToPagedResultAsync(page, ct);

    /// <summary>Suggests the next government asset number; staff may still change it.</summary>
    public async Task<GovAssetNoProposal> ProposeGovAssetNoAsync(Guid categoryId, DateOnly? purchaseDate, CancellationToken ct)
    {
        if (purchaseDate is { } date && !DateRules.HasChristianYear(date))
        {
            throw new ValidationFailedException("purchaseDate", Messages.ChristianYearRequired);
        }

        var category = await db.AssetCategories.AsNoTracking()
            .Where(c => c.Id == categoryId)
            .Select(c => new { c.GovCodePrefix })
            .SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException();
        if (category.GovCodePrefix is not { } prefix)
        {
            return new GovAssetNoProposal(null);
        }

        var fiscalYear = GovAssetNumber.FiscalYearBe(purchaseDate ?? BangkokTime.Today(timeProvider));
        var pattern = GovAssetNumber.LikePattern(prefix, fiscalYear);
        var existing = await db.Assets.AsNoTracking()
            .Where(a => a.GovAssetNo != null && EF.Functions.Like(a.GovAssetNo, pattern))
            .Select(a => a.GovAssetNo!)
            .ToListAsync(ct);

        var highest = 0;
        foreach (var number in existing)
        {
            if (GovAssetNumber.TryParseRunning(number, prefix, fiscalYear, out var running))
            {
                highest = Math.Max(highest, running);
            }
        }

        return new GovAssetNoProposal(GovAssetNumber.Format(prefix, highest + 1, fiscalYear));
    }

    public async Task<AssetDetailDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.Assets.AsNoTracking().Where(a => a.Id == id).Select(ToDetail).SingleOrDefaultAsync(ct)
        ?? throw new NotFoundException();

    public async Task<AssetDetailDto> GetByCodeAsync(string assetCode, CancellationToken ct)
    {
        var code = assetCode.Trim().ToUpperInvariant();
        return await db.Assets.AsNoTracking().Where(a => a.AssetCode == code).Select(ToDetail).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException();
    }

    public async Task<AssetDetailDto> CreateAsync(CreateAssetRequest request, CancellationToken ct)
    {
        var asset = await PrepareNewAsync(request, ct);

        // Last, so a rejected request does not use up a number.
        asset.AssetCode = await codes.NextAsync(ct);
        db.Assets.Add(asset);
        AddFirstHolderMovement(asset);
        await db.SaveChangesAsync(ct);
        return await GetAsync(asset.Id, ct);
    }

    /// <summary>
    /// An asset that starts with a holder gets an assignment in its history, so the history and the ledger report
    /// begin with its first holder. Call it when the new asset is added; the caller saves.
    /// </summary>
    public void AddFirstHolderMovement(Asset asset)
    {
        if (asset.HolderUserId is not { } holderId)
        {
            return;
        }

        var actorId = currentUser.UserId ?? throw new InvalidOperationException("A new asset needs a signed-in user.");
        var movement = MovementsService.NewMovement(
            timeProvider, asset, MovementType.Assign, actorId, "มอบหมายเมื่อเพิ่มทรัพย์สินเข้าระบบ", toHolderId: holderId);
        movement.FromHolderId = null;
        db.AssetMovements.Add(movement);
    }

    /// <summary>
    /// Checks a new asset against every rule and fills it in, without numbering, adding or saving it. The Excel
    /// import uses it to check a whole file first: a trial run must not use up asset code numbers.
    /// </summary>
    public async Task<Asset> PrepareNewAsync(CreateAssetRequest request, CancellationToken ct)
    {
        var asset = new Asset
        {
            LocationId = request.LocationId,
            DepartmentId = request.DepartmentId,
            HolderUserId = request.HolderUserId,
            Status = request.Status,
        };

        await EnsureLocationUsableAsync(request.LocationId, ct);
        if (request.DepartmentId is { } departmentId && !await db.Departments.AnyAsync(d => d.Id == departmentId && d.IsActive, ct))
        {
            throw new ValidationFailedException("departmentId", ReferenceNotFound);
        }

        if (request.HolderUserId is { } holderId && !await db.Users.AnyAsync(u => u.Id == holderId && u.IsActive, ct))
        {
            throw new ValidationFailedException("holderUserId", ReferenceNotFound);
        }

        // A key scanned from a sticker is treated like a typed one. A typed key wins.
        var licenseKey = TextNormalize.TrimToNull(request.LicenseKey) ?? LicenseKeyText.Extract(request.QrRaw);
        if (licenseKey?.Length > AssetRules.MaxLicenseKeyLength)
        {
            throw new ValidationFailedException("licenseKey", "License Key ยาวเกินไป");
        }

        await ApplyFieldsAsync(asset, request, licenseKey, ct);
        StoreLicenseKey(asset, licenseKey);
        return asset;
    }

    public async Task<AssetDetailDto> UpdateAsync(Guid id, UpdateAssetRequest request, CancellationToken ct)
    {
        var asset = await LoadForChangeAsync(id, request.RowVersion, ct);
        await ApplyFieldsAsync(asset, request, CurrentLicenseKey(asset), ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>The only way to read a key. A reveal that cannot be recorded does not happen.</summary>
    public async Task<RevealedLicenseKey> RevealLicenseKeyAsync(Guid id, CancellationToken ct)
    {
        var asset = await db.Assets.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, ct) ?? throw new NotFoundException();
        var licenseKey = CurrentLicenseKey(asset);
        if (licenseKey is null)
        {
            throw new NotFoundException("ไม่พบ License Key");
        }

        audit.Add(AuditAction.LicenseKeyReveal, nameof(Asset), id.ToString());
        await db.SaveChangesAsync(ct);
        return new RevealedLicenseKey(licenseKey);
    }

    public async Task<AssetDetailDto> UpdateLicenseKeyAsync(Guid id, UpdateLicenseKeyRequest request, CancellationToken ct)
    {
        var asset = await LoadForChangeAsync(id, request.RowVersion, ct);
        var licenseKey = TextNormalize.TrimToNull(request.LicenseKey);
        StoreLicenseKey(asset, licenseKey);
        asset.Spec = Masked(asset.Spec, licenseKey, AssetRules.MaxSpecLength, "spec");
        asset.QrRaw = Masked(asset.QrRaw, licenseKey, AssetRules.MaxQrRawLength, "qrRaw");
        // Text kept from earlier stock-count scans may hold the key now that it is known.
        var scans = await db.StockCountItems.Where(i => i.AssetId == id && i.RawScan != null).ToListAsync(ct);
        foreach (var scan in scans)
        {
            scan.RawScan = LicenseKeyText.Redact(scan.RawScan, licenseKey);
        }

        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    private async Task<Asset> LoadForChangeAsync(Guid id, uint rowVersion, CancellationToken ct)
    {
        var asset = await db.Assets.SingleOrDefaultAsync(a => a.Id == id, ct) ?? throw new NotFoundException();
        if (asset.Status == AssetStatus.Disposed)
        {
            throw new DomainException(Messages.AssetDisposedLocked);
        }

        // Checked here too: a request that changes nothing sends no UPDATE for the database to reject.
        if (asset.RowVersion != rowVersion)
        {
            throw new DomainException(Messages.ConcurrencyConflict);
        }

        db.Entry(asset).Property(a => a.RowVersion).OriginalValue = rowVersion;
        return asset;
    }

    private string? CurrentLicenseKey(Asset asset) =>
        asset.LicenseKeyEncrypted is { } encrypted ? licenseKeys.Unprotect(asset.Id, encrypted) : asset.LicenseKey;

    private void StoreLicenseKey(Asset asset, string? licenseKey)
    {
        asset.LicenseKeyEncrypted = licenseKey is null ? null : licenseKeys.Protect(asset.Id, licenseKey);
        asset.LicenseKey = licenseKeyOptions.Value.KeepPlaintextCopy ? licenseKey : null;
    }

    /// <summary>Free text is stored, audited and returned, so a license key must never stay in it.</summary>
    private static string? Masked(string? text, string? licenseKey, int maxLength, string field)
    {
        var value = LicenseKeyText.Redact(TextNormalize.TrimToNull(text), licenseKey);
        return value?.Length > maxLength ? throw new ValidationFailedException(field, "ข้อความยาวเกินไป") : value;
    }

    private async Task ApplyFieldsAsync(Asset asset, IAssetFields fields, string? licenseKey, CancellationToken ct)
    {
        // A value the asset already has stays valid even if that record was deactivated later.
        if (fields.CategoryId != asset.CategoryId
            && !await db.AssetCategories.AnyAsync(c => c.Id == fields.CategoryId && c.IsActive, ct))
        {
            throw new ValidationFailedException("categoryId", ReferenceNotFound);
        }

        var vendorId = await ResolveVendorAsync(fields, ct);
        var serial = NormalizeSerial(fields.SerialNumber);
        var govAssetNo = TextNormalize.TrimToNull(fields.GovAssetNo);
        await EnsureUniqueAsync(asset, serial, govAssetNo, ct);

        asset.CategoryId = fields.CategoryId;
        asset.Brand = fields.Brand.Trim();
        asset.Model = fields.Model.Trim();
        asset.Spec = Masked(fields.Spec, licenseKey, AssetRules.MaxSpecLength, "spec");
        asset.SerialNumber = serial;
        asset.GovAssetNo = govAssetNo;
        asset.PurchaseDate = fields.PurchaseDate;
        asset.PurchasePrice = fields.PurchasePrice;
        asset.VendorId = vendorId;
        asset.ContractId = fields.ContractId;
        asset.WarrantyStart = fields.WarrantyStart;
        asset.WarrantyEnd = fields.WarrantyEnd;
        asset.LicenseExpiry = fields.LicenseExpiry;
        asset.NextMaintenanceDate = fields.NextMaintenanceDate;
        asset.QrRaw = Masked(fields.QrRaw, licenseKey, AssetRules.MaxQrRawLength, "qrRaw");
        asset.Notes = TextNormalize.TrimToNull(fields.Notes);
    }

    private async Task<Guid?> ResolveVendorAsync(IAssetFields fields, CancellationToken ct)
    {
        if (fields.VendorId is { } vendorId && !await db.Vendors.AnyAsync(v => v.Id == vendorId, ct))
        {
            throw new ValidationFailedException("vendorId", ReferenceNotFound);
        }

        if (fields.ContractId is not { } contractId)
        {
            return fields.VendorId;
        }

        var contract = await db.Contracts.AsNoTracking()
            .Where(c => c.Id == contractId)
            .Select(c => new { c.VendorId })
            .SingleOrDefaultAsync(ct)
            ?? throw new ValidationFailedException("contractId", ReferenceNotFound);

        if (fields.VendorId is not null && fields.VendorId != contract.VendorId)
        {
            throw new ValidationFailedException("contractId", "สัญญาไม่ตรงกับผู้ขายที่เลือก");
        }

        return contract.VendorId;
    }

    private async Task EnsureUniqueAsync(Asset asset, string? serial, string? govAssetNo, CancellationToken ct)
    {
        if (serial is not null)
        {
            var owner = await db.Assets.AsNoTracking()
                .Where(a => a.SerialNumber == serial && a.Id != asset.Id)
                .Select(a => a.AssetCode)
                .FirstOrDefaultAsync(ct);
            if (owner is not null)
            {
                throw new DomainException($"Serial Number นี้มีอยู่ในระบบแล้ว ({owner})");
            }
        }

        if (govAssetNo is not null)
        {
            var owner = await db.Assets.AsNoTracking()
                .Where(a => a.GovAssetNo == govAssetNo && a.Id != asset.Id)
                .Select(a => a.AssetCode)
                .FirstOrDefaultAsync(ct);
            if (owner is not null)
            {
                throw new DomainException($"เลขครุภัณฑ์นี้มีอยู่ในระบบแล้ว ({owner})");
            }
        }
    }

    private async Task EnsureLocationUsableAsync(Guid locationId, CancellationToken ct)
    {
        if (!await db.Locations.AnyAsync(l => l.Id == locationId && l.IsActive, ct))
        {
            throw new ValidationFailedException("locationId", ReferenceNotFound);
        }
    }
}
