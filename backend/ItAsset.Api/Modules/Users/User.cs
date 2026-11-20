using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.MasterData.Departments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItAsset.Api.Modules.Users;

public class User : Entity
{
    public const string LocalProvider = "LOCAL";

    /// <summary>Signs in with the organisation directory (LDAP / Active Directory); ExternalId holds its DN.</summary>
    public const string DirectoryProvider = "LDAP";

    /// <summary>Always stored in lower case.</summary>
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? Email { get; set; }
    public UserRole Role { get; set; }
    public Guid? DepartmentId { get; set; }
    public Department? Department { get; set; }
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
    public int FailedLoginCount { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public string AuthProvider { get; set; } = LocalProvider;
    public string? ExternalId { get; set; }

    /// <summary>The LINE account that receives the daily digest, once the person has linked it.</summary>
    public string? LineUserId { get; set; }

    /// <summary>One-time code the person sends to the official LINE account to link it; never shown in the audit log.</summary>
    public string? LineLinkCode { get; set; }

    public DateTimeOffset? LineLinkCodeExpiresAt { get; set; }

    public static string NormalizeUsername(string username) => username.Trim().ToLowerInvariant();
}

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.Property(u => u.Username).HasMaxLength(100);
        builder.Property(u => u.PasswordHash).HasMaxLength(100);
        builder.Property(u => u.FullName).HasMaxLength(200);
        builder.Property(u => u.Email).HasMaxLength(200);
        builder.Property(u => u.AuthProvider).HasMaxLength(20);
        builder.Property(u => u.ExternalId).HasMaxLength(200);
        builder.Property(u => u.LineUserId).HasMaxLength(64);
        builder.Property(u => u.LineLinkCode).HasMaxLength(16);
        builder.HasIndex(u => u.LineUserId).IsUnique().HasFilter("line_user_id IS NOT NULL");
        builder.HasIndex(u => u.LineLinkCode).IsUnique().HasFilter("line_link_code IS NOT NULL");
        builder.HasIndex(u => u.Username).IsUnique();
    }
}
