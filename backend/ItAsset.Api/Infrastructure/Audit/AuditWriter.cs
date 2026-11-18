using System.Text.Json;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;

namespace ItAsset.Api.Infrastructure.Audit;

public interface IAuditWriter
{
    /// <summary>Queues an audit row for events the interceptor cannot see. The caller saves it.</summary>
    void Add(AuditAction action, string entityType, string? entityId, object? before = null, object? after = null);
}

public sealed class AuditWriter(AppDbContext db, ICurrentUser currentUser, TimeProvider timeProvider) : IAuditWriter
{
    public void Add(AuditAction action, string entityType, string? entityId, object? before = null, object? after = null) =>
        db.AuditLogs.Add(new AuditLog
        {
            At = timeProvider.GetUtcNow(),
            UserId = currentUser.UserId,
            Ip = currentUser.IpAddress,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Before = ToJson(before),
            After = ToJson(after),
        });

    private static string? ToJson(object? value) =>
        value is null ? null : JsonSerializer.Serialize(value, value.GetType(), ApiJson.Options);
}
