namespace ItAsset.Api.Modules.Maintenance;

public sealed record ReportRepairRequest(Guid AssetId, string Symptom);

/// <summary>For staff. Includes what is needed to hand a repair to the vendor under warranty.</summary>
public sealed record MaintenanceDto(
    Guid Id,
    Guid AssetId,
    string AssetCode,
    string AssetName,
    MaintenanceKind Kind,
    string Symptom,
    MaintenanceStatus Status,
    string ReportedByName,
    Guid? AssignedToId,
    string? AssignedToName,
    string? VendorTicketNo,
    decimal? Cost,
    string? Resolution,
    DateTimeOffset ReportedAt,
    DateTimeOffset? ResolvedAt,
    DateOnly? WarrantyEnd,
    string? ServiceDeskPhone,
    string? ContractNo);

/// <summary>For the person who reported. No cost, ticket number or other internal detail.</summary>
public sealed record MyMaintenanceDto(
    Guid Id,
    string AssetCode,
    string AssetName,
    string Symptom,
    MaintenanceStatus Status,
    string? Resolution,
    DateTimeOffset ReportedAt,
    DateTimeOffset? ResolvedAt);

public sealed record SendToVendorRequest(string? VendorTicketNo);

public sealed record ResolveRepairRequest(string? Resolution, decimal? Cost);

public sealed record CancelMaintenanceRequest(string? Note);

public sealed record AssignRepairRequest(Guid AssigneeId);

/// <summary>A staff member a repair can be given to.</summary>
public sealed record AssigneeDto(Guid Id, string FullName);

public sealed record RecordPreventiveRequest(Guid AssetId, DateOnly PerformedOn, string? Note, decimal? Cost);
