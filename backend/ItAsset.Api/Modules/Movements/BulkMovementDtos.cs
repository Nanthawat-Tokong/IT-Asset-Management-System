using ItAsset.Api.Modules.Assets;

namespace ItAsset.Api.Modules.Movements;

/// <summary>Moves every asset to the same place and/or department; the holder never changes.</summary>
public sealed record BulkTransferRequest(IReadOnlyList<Guid>? AssetIds, Guid? ToLocationId, Guid? ToDepartmentId, string? Note);

public sealed record BulkAssignRequest(IReadOnlyList<Guid>? AssetIds, Guid? HolderId, string? Note);

public sealed record BulkUnassignRequest(IReadOnlyList<Guid>? AssetIds, string? Note);

/// <summary>Where an asset is, by name, before or after the action.</summary>
public sealed record BulkPlace(string Location, string? Department, string? Holder, AssetStatus Status);

/// <summary>
/// One asset of a batch. In a preview, Ok means it would pass; after execute, that it was changed.
/// To is null for a skipped asset; AssetCode and From are null when the asset does not exist.
/// </summary>
public sealed record BulkItemResult(
    Guid AssetId,
    string? AssetCode,
    string? Description,
    bool Ok,
    string? Reason,
    BulkPlace? From,
    BulkPlace? To);

public sealed record BulkResult(IReadOnlyList<BulkItemResult> Items, int Succeeded, int Skipped);
