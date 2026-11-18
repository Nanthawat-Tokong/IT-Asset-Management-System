namespace ItAsset.Api.Modules.MasterData.Contracts;

public sealed record ContractDto(
    Guid Id,
    string ContractNo,
    Guid VendorId,
    string VendorName,
    DateOnly StartDate,
    DateOnly EndDate,
    string? Description);

public sealed record SaveContractRequest(
    string ContractNo,
    Guid VendorId,
    DateOnly StartDate,
    DateOnly EndDate,
    string? Description);
