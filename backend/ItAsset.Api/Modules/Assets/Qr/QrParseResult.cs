namespace ItAsset.Api.Modules.Assets.Qr;

/// <summary>What could be read from a QR text. Anything not found stays null.</summary>
public sealed record QrParseResult(
    string? SystemAssetCode = null,
    string? SerialNumber = null,
    string? Brand = null,
    string? Model = null,
    DateOnly? WarrantyStart = null,
    DateOnly? WarrantyEnd = null,
    string? ContractNo = null,
    string? VendorName = null,
    string? VendorCode = null,
    string? ServiceDeskPhone = null,
    string? DepartmentName = null,
    string? SpecExtras = null,
    string? UnreadWarranty = null,
    bool HasLicenseKey = false)
{
    /// <summary>False means nothing was understood: staff check the raw text and match it by hand.</summary>
    public bool IsRecognized =>
        SystemAssetCode is not null
        || SerialNumber is not null
        || Brand is not null
        || Model is not null
        || WarrantyStart is not null
        || WarrantyEnd is not null
        || ContractNo is not null
        || VendorName is not null
        || VendorCode is not null
        || ServiceDeskPhone is not null
        || DepartmentName is not null
        || SpecExtras is not null
        || HasLicenseKey;
}
