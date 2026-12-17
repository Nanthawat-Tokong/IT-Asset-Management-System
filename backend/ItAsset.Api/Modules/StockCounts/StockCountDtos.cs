namespace ItAsset.Api.Modules.StockCounts;

public sealed record OpenStockCountRequest(string? Name);

public sealed record StockCountDto(
    Guid Id,
    string Name,
    int FiscalYear,
    StockCountStatus Status,
    Guid OpenedBy,
    DateTimeOffset OpenedAt,
    DateTimeOffset? ClosedAt,
    int Total,
    int Pending,
    int Found,
    int Misplaced,
    int Missing);

public enum ScanOutcome
{
    Found,
    Misplaced,
    AlreadyScanned,
    NotInCount,
    NotFound,
}

/// <summary><see cref="ScannedAt"/>: when the phone made the scan, for scans queued offline and sent later.</summary>
public sealed record ScanRequest(string? Text, Guid? LocationId, DateTimeOffset? ScannedAt = null);

/// <summary>What a scan did. <see cref="RawText"/> is the scanned text with any license key masked.</summary>
public sealed record ScanResultDto(
    ScanOutcome Outcome,
    Guid? AssetId,
    string? AssetCode,
    string? AssetName,
    string RawText);

public sealed record StockCountItemDto(
    Guid AssetId,
    string AssetCode,
    string? Brand,
    string? Model,
    string? SerialNumber,
    Guid ExpectedLocationId,
    string ExpectedLocationName,
    StockCountResult Result,
    Guid? FoundLocationId,
    string? FoundLocationName,
    DateTimeOffset? ScannedAt);
