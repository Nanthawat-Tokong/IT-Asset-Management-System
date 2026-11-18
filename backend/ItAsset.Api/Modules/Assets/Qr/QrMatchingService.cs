using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Text;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Assets.Qr;

/// <summary>Connects what a QR text says to records already in the system.</summary>
public sealed class QrMatchingService(AppDbContext db)
{
    public async Task<ParseQrResponse> MatchAsync(string text, CancellationToken ct)
    {
        var parsed = QrTextParser.Parse(text);
        var contract = parsed.ContractNo is { } contractNo
            ? await db.Contracts.AsNoTracking()
                .Where(c => c.ContractNo == contractNo)
                .Select(c => new { c.Id, c.VendorId })
                .SingleOrDefaultAsync(ct)
            : null;

        var vendorId = await FindVendorAsync(parsed, ct) ?? contract?.VendorId;
        var departmentId = await FindDepartmentAsync(parsed, ct);
        var existing = await FindAssetAsync(parsed, ct);

        return new ParseQrResponse(parsed, vendorId, contract?.Id, departmentId, existing, LicenseKeyText.Redact(text)!);
    }

    private async Task<Guid?> FindVendorAsync(QrParseResult parsed, CancellationToken ct)
    {
        if (parsed.VendorCode is { } vendorCode)
        {
            var code = vendorCode.ToLower();
            var byCode = await db.Vendors.AsNoTracking()
                .Where(v => v.VendorCode != null && v.VendorCode.ToLower() == code)
                .Select(v => (Guid?)v.Id)
                .FirstOrDefaultAsync(ct);
            if (byCode is not null)
            {
                return byCode;
            }
        }

        if (parsed.VendorName is not { } vendorName)
        {
            return null;
        }

        var name = TextNormalize.CollapseSpaces(vendorName).ToLower();
        return await db.Vendors.AsNoTracking()
            .Where(v => v.Name.ToLower() == name)
            .Select(v => (Guid?)v.Id)
            .FirstOrDefaultAsync(ct);
    }

    private async Task<Guid?> FindDepartmentAsync(QrParseResult parsed, CancellationToken ct)
    {
        if (parsed.DepartmentName is not { } departmentName)
        {
            return null;
        }

        return await db.Departments.AsNoTracking()
            .Where(d => d.Name == departmentName && d.IsActive)
            .Select(d => (Guid?)d.Id)
            .FirstOrDefaultAsync(ct);
    }

    private async Task<ExistingAssetRef?> FindAssetAsync(QrParseResult parsed, CancellationToken ct)
    {
        var serial = AssetsService.NormalizeSerial(parsed.SerialNumber);
        if (parsed.SystemAssetCode is null && serial is null)
        {
            return null;
        }

        return await db.Assets.AsNoTracking()
            .Where(a => a.AssetCode == parsed.SystemAssetCode || (serial != null && a.SerialNumber == serial))
            .Select(a => new ExistingAssetRef(a.Id, a.AssetCode))
            .FirstOrDefaultAsync(ct);
    }
}
