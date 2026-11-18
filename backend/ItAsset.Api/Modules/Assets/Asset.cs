using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.MasterData.Categories;
using ItAsset.Api.Modules.MasterData.Contracts;
using ItAsset.Api.Modules.MasterData.Departments;
using ItAsset.Api.Modules.MasterData.Locations;
using ItAsset.Api.Modules.MasterData.Vendors;
using ItAsset.Api.Modules.Users;

namespace ItAsset.Api.Modules.Assets;

public class Asset : Entity
{
    public string AssetCode { get; set; } = "";
    public string? GovAssetNo { get; set; }
    public Guid CategoryId { get; set; }
    public AssetCategory Category { get; set; } = null!;
    public string Brand { get; set; } = "";
    public string Model { get; set; } = "";
    public string? Spec { get; set; }
    public string? SerialNumber { get; set; }
    public DateOnly? PurchaseDate { get; set; }
    public decimal? PurchasePrice { get; set; }
    public Guid? VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    public Guid? ContractId { get; set; }
    public Contract? Contract { get; set; }
    public DateOnly? WarrantyStart { get; set; }
    public DateOnly? WarrantyEnd { get; set; }
    /// <summary>Old plain text column. Kept until every value is encrypted and a restore has been proven.</summary>
    public string? LicenseKey { get; set; }
    /// <summary>AES-256-GCM, see <c>LicenseKeyProtector</c>. Takes priority over <see cref="LicenseKey"/>.</summary>
    public string? LicenseKeyEncrypted { get; set; }
    public DateOnly? LicenseExpiry { get; set; }
    public Guid LocationId { get; set; }
    public Location Location { get; set; } = null!;
    public Guid? DepartmentId { get; set; }
    public Department? Department { get; set; }
    public Guid? HolderUserId { get; set; }
    public User? Holder { get; set; }
    public AssetStatus Status { get; set; }
    public AssetStatus? StatusBeforeRepair { get; set; }
    public DateOnly? NextMaintenanceDate { get; set; }
    public string? QrRaw { get; set; }
    public string? Notes { get; set; }

    /// <summary>PostgreSQL xmin: changes on every update, used for optimistic concurrency.</summary>
    public uint RowVersion { get; set; }
}
