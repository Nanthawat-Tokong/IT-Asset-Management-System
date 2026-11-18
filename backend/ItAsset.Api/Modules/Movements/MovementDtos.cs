namespace ItAsset.Api.Modules.Movements;

public sealed record AssignAssetRequest(Guid? HolderId, string? Note);

public sealed record UnassignAssetRequest(string? Note);
