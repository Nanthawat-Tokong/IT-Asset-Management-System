namespace ItAsset.Api.Modules.MasterData.Vendors;

public sealed record VendorDto(Guid Id, string Name, string? VendorCode, string? ServiceDeskPhone, string? Email, string? ContactNote);

public sealed record SaveVendorRequest(string Name, string? VendorCode, string? ServiceDeskPhone, string? Email, string? ContactNote);
