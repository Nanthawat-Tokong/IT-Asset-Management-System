using System.Text.Json;
using ItAsset.Api.Infrastructure.Audit;

namespace ItAsset.Api.Modules.Audit;

public sealed record AuditLogDto(
    long Id,
    DateTimeOffset At,
    Guid? UserId,
    string? UserFullName,
    AuditAction Action,
    string EntityType,
    string? EntityId,
    JsonElement? Before,
    JsonElement? After,
    string? Ip);

/// <summary>Query string of GET /audit-logs. "From" is included, "To" is not.</summary>
public sealed class AuditLogQuery
{
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public Guid? UserId { get; set; }
    public string? Action { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
}
