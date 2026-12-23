using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItAsset.Api.Modules.Notifications;

public enum NotificationType
{
    WarrantyExpiring,
    LicenseExpiring,
    MaintenanceDue,
    LoanOverdue,
    LoanRequested,
    RepairReported,
    RequestDecided,
    RepairAssigned,
    RepairResolved,
    LoanHandover,
}

public static class NotificationRules
{
    public const int MaxMessageLength = 500;
    public const int MaxLinkLength = 200;
    public const int MaxDedupKeyLength = 200;
}

public class Notification : Entity
{
    public Guid UserId { get; set; }
    public NotificationType Type { get; set; }
    public Guid? AssetId { get; set; }
    public string Message { get; set; } = "";
    public string? Link { get; set; }
    public bool IsRead { get; set; }
    /// <summary>Same key for the same user = the same alert; stops the daily scan from repeating itself.</summary>
    public string? DedupKey { get; set; }
    /// <summary>True for scan alerts still waiting for the daily digest email.</summary>
    public bool EmailPending { get; set; }
}

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.Property(n => n.Message).HasMaxLength(NotificationRules.MaxMessageLength);
        builder.Property(n => n.Link).HasMaxLength(NotificationRules.MaxLinkLength);
        builder.Property(n => n.DedupKey).HasMaxLength(NotificationRules.MaxDedupKeyLength);
        builder.HasIndex(n => new { n.UserId, n.DedupKey }).IsUnique().HasFilter("dedup_key IS NOT NULL");
        builder.HasIndex(n => new { n.UserId, n.IsRead });
        builder.HasOne<User>().WithMany().HasForeignKey(n => n.UserId);
        builder.HasOne<Asset>().WithMany().HasForeignKey(n => n.AssetId);
    }
}
