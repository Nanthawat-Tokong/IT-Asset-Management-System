using System.Text.Json;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Attachments;
using ItAsset.Api.Modules.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ItAsset.Api.Infrastructure.Audit;

/// <summary>Writes one audit row per changed entity, in the same transaction as the change.</summary>
public sealed class AuditInterceptor(TimeProvider timeProvider, ICurrentUser currentUser) : SaveChangesInterceptor
{
    private const string Mask = "***";

    private static readonly HashSet<string> MaskedProperties = ["PasswordHash", "LicenseKey", "LicenseKeyEncrypted", "RawScan"];

    private static readonly HashSet<string> IgnoredProperties =
        ["FailedLoginCount", "LockedUntil", "UpdatedAt", "UpdatedBy", "RowVersion"];

    // The bytes of a file are never copied into the audit log; its AssetAttachment or ContractAttachment row is audited.
    private static readonly HashSet<Type> IgnoredEntities = [typeof(AuditLog), typeof(RefreshToken), typeof(AttachmentContent), typeof(Modules.MasterData.Contracts.ContractAttachmentContent)];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        WriteAudit(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        WriteAudit(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void WriteAudit(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        context.ChangeTracker.DetectChanges();
        var rows = context.ChangeTracker.Entries()
            .Where(entry => !IgnoredEntities.Contains(entry.Metadata.ClrType))
            .Select(ToAuditLog)
            .OfType<AuditLog>()
            .ToList();

        context.Set<AuditLog>().AddRange(rows);
    }

    private AuditLog? ToAuditLog(EntityEntry entry) => entry.State switch
    {
        EntityState.Added => NewRow(entry, AuditAction.Create, before: null, after: Snapshot(entry, p => p.CurrentValue)),
        EntityState.Deleted => NewRow(entry, AuditAction.Delete, before: Snapshot(entry, p => p.OriginalValue), after: null),
        EntityState.Modified => ToUpdateRow(entry),
        _ => null,
    };

    private AuditLog? ToUpdateRow(EntityEntry entry)
    {
        var changed = AuditedProperties(entry)
            .Where(p => p.IsModified && !Equals(p.OriginalValue, p.CurrentValue))
            .ToList();

        return changed.Count == 0
            ? null
            : NewRow(entry, AuditAction.Update, ToValues(changed, p => p.OriginalValue), ToValues(changed, p => p.CurrentValue));
    }

    private AuditLog NewRow(
        EntityEntry entry,
        AuditAction action,
        Dictionary<string, object?>? before,
        Dictionary<string, object?>? after) => new()
        {
            At = timeProvider.GetUtcNow(),
            UserId = currentUser.UserId,
            Ip = currentUser.IpAddress,
            Action = action,
            EntityType = entry.Metadata.ClrType.Name,
            EntityId = PrimaryKey(entry),
            Before = ToJson(before),
            After = ToJson(after),
        };

    private static string? PrimaryKey(EntityEntry entry)
    {
        var key = entry.Metadata.FindPrimaryKey();
        return key is null ? null : string.Join(",", key.Properties.Select(p => entry.Property(p.Name).CurrentValue));
    }

    private static Dictionary<string, object?> Snapshot(EntityEntry entry, Func<PropertyEntry, object?> value) =>
        ToValues(AuditedProperties(entry), value);

    private static IEnumerable<PropertyEntry> AuditedProperties(EntityEntry entry) =>
        entry.Properties.Where(p => !IgnoredProperties.Contains(p.Metadata.Name));

    private static Dictionary<string, object?> ToValues(IEnumerable<PropertyEntry> properties, Func<PropertyEntry, object?> value) =>
        properties.ToDictionary(
            p => JsonNamingPolicy.CamelCase.ConvertName(p.Metadata.Name),
            p => MaskedProperties.Contains(p.Metadata.Name) ? Mask : value(p));

    private static string? ToJson(Dictionary<string, object?>? values) =>
        values is null ? null : JsonSerializer.Serialize(values, ApiJson.Options);
}
