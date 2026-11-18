using System.Text.Json.Serialization;
using ItAsset.Api.Modules.MasterData.Categories;

namespace ItAsset.Api.Modules.Assets;

/// <summary>The fields a person may edit on an asset, both when creating and when updating it.</summary>
public interface IAssetFields
{
    Guid CategoryId { get; }
    string Brand { get; }
    string Model { get; }
    string? Spec { get; }
    string? SerialNumber { get; }
    string? GovAssetNo { get; }
    DateOnly? PurchaseDate { get; }
    decimal? PurchasePrice { get; }
    Guid? VendorId { get; }
    Guid? ContractId { get; }
    DateOnly? WarrantyStart { get; }
    DateOnly? WarrantyEnd { get; }
    DateOnly? LicenseExpiry { get; }
    DateOnly? NextMaintenanceDate { get; }
    string? QrRaw { get; }
    string? Notes { get; }
}

public sealed record CreateAssetRequest(
    Guid CategoryId,
    string Brand,
    string Model,
    string? Spec,
    string? SerialNumber,
    string? GovAssetNo,
    DateOnly? PurchaseDate,
    decimal? PurchasePrice,
    Guid? VendorId,
    Guid? ContractId,
    DateOnly? WarrantyStart,
    DateOnly? WarrantyEnd,
    string? LicenseKey,
    DateOnly? LicenseExpiry,
    Guid LocationId,
    Guid? DepartmentId,
    Guid? HolderUserId,
    [property: JsonRequired] AssetStatus Status,
    DateOnly? NextMaintenanceDate,
    string? QrRaw,
    string? Notes) : IAssetFields;

/// <summary>Status, holder, location and department change only through actions, never through this form.</summary>
public sealed record UpdateAssetRequest(
    Guid CategoryId,
    string Brand,
    string Model,
    string? Spec,
    string? SerialNumber,
    string? GovAssetNo,
    DateOnly? PurchaseDate,
    decimal? PurchasePrice,
    Guid? VendorId,
    Guid? ContractId,
    DateOnly? WarrantyStart,
    DateOnly? WarrantyEnd,
    DateOnly? LicenseExpiry,
    DateOnly? NextMaintenanceDate,
    string? QrRaw,
    string? Notes,
    uint RowVersion) : IAssetFields;

public sealed record AssetDetailDto(
    Guid Id,
    string AssetCode,
    string? GovAssetNo,
    Guid CategoryId,
    string CategoryName,
    CategoryKind CategoryKind,
    string Brand,
    string Model,
    string? Spec,
    string? SerialNumber,
    DateOnly? PurchaseDate,
    decimal? PurchasePrice,
    Guid? VendorId,
    string? VendorName,
    string? VendorServiceDeskPhone,
    Guid? ContractId,
    string? ContractNo,
    DateOnly? WarrantyStart,
    DateOnly? WarrantyEnd,
    bool HasLicenseKey,
    DateOnly? LicenseExpiry,
    Guid LocationId,
    string LocationName,
    Guid? DepartmentId,
    string? DepartmentName,
    Guid? HolderUserId,
    string? HolderName,
    AssetStatus Status,
    DateOnly? NextMaintenanceDate,
    string? QrRaw,
    string? Notes,
    uint RowVersion,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record AssetListItemDto(
    Guid Id,
    string AssetCode,
    string? GovAssetNo,
    string CategoryName,
    string Brand,
    string Model,
    string? SerialNumber,
    AssetStatus Status,
    string LocationName,
    string? DepartmentName,
    string? HolderName,
    DateOnly? WarrantyEnd);

public sealed record RevealedLicenseKey(string LicenseKey);

/// <summary>Sets a new key, or removes the key when <see cref="LicenseKey"/> is null.</summary>
public sealed record UpdateLicenseKeyRequest(string? LicenseKey, [property: JsonRequired] uint RowVersion);
