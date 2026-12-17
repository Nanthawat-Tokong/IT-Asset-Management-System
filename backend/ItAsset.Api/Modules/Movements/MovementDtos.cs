namespace ItAsset.Api.Modules.Movements;

public sealed record AssignAssetRequest(Guid? HolderId, string? Note);

public sealed record UnassignAssetRequest(string? Note);

/// <summary>A value left out (null) stays as it is.</summary>
public sealed record TransferAssetRequest(Guid? ToLocationId, Guid? ToDepartmentId, Guid? ToHolderId, string? Note);

public sealed record MovementDto(
    Guid Id,
    MovementType Type,
    string? FromHolderName,
    string? ToHolderName,
    string? FromLocationName,
    string? ToLocationName,
    string? FromDepartmentName,
    string? ToDepartmentName,
    Guid? LoanRequestId,
    string PerformedByName,
    DateTimeOffset PerformedAt,
    string? Note);
