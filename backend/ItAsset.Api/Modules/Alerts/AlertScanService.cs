using System.Text.Json;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Time;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Loans;
using ItAsset.Api.Modules.Notifications;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Alerts;

/// <summary>
/// The daily scan: warranty, licence and maintenance dates that are close, and loans that are overdue.
/// Safe to run twice a day: <c>dedup_key</c> makes a repeated alert a no-op.
/// </summary>
public sealed class AlertScanService(AppDbContext db, NotificationService notifications, TimeProvider timeProvider)
{
    public const string ThresholdsKey = "alert.thresholds_days";
    public const string RunTimeKey = "alert.daily_run_time";
    public const string RecipientRoleKey = "alert.email_recipients_role";
    /// <summary>Thai calendar date (yyyy-MM-dd) of the last finished daily run; lets a restart make up a missed run.</summary>
    public const string LastRunKey = "alert.last_run_date";
    public static readonly TimeOnly DefaultRunTime = new(7, 0);
    private static readonly int[] DefaultThresholds = [90, 30, 7];

    public async Task<int> RunAsync(CancellationToken ct)
    {
        var today = BangkokTime.Today(timeProvider);
        var thresholds = await LoadThresholdsAsync(ct);
        var mailAdminsOnly = await ReadRecipientRoleAsync(db, ct) == "ADMIN";
        var staff = await db.Users.AsNoTracking()
            .Where(u => u.IsActive && (u.Role == UserRole.Admin || u.Role == UserRole.Staff))
            .Select(u => new { u.Id, u.Role }).ToListAsync(ct);
        var staffIds = staff.Select(u => u.Id).ToList();
        // Everyone on the team gets the in-app alert; the email setting only narrows who is mailed.
        var mailedIds = staff.Where(u => !mailAdminsOnly || u.Role == UserRole.Admin).Select(u => u.Id).ToHashSet();

        var candidates = new List<(Guid UserId, NotificationType Type, Guid? AssetId, string Message, string Link, string Key, bool Mail)>();
        var limit = today.AddDays(thresholds.Max());

        var dated = await db.Assets.AsNoTracking()
            .Where(a => a.Status != AssetStatus.Disposed
                && ((a.WarrantyEnd != null && a.WarrantyEnd >= today && a.WarrantyEnd <= limit)
                    || (a.LicenseExpiry != null && a.LicenseExpiry >= today && a.LicenseExpiry <= limit)
                    || (a.NextMaintenanceDate != null && a.NextMaintenanceDate >= today && a.NextMaintenanceDate <= limit)))
            .Select(a => new { a.Id, a.AssetCode, a.WarrantyEnd, a.LicenseExpiry, a.NextMaintenanceDate })
            .ToListAsync(ct);
        foreach (var asset in dated)
        {
            Add(NotificationType.WarrantyExpiring, "ประกันของ", asset.Id, asset.AssetCode, asset.WarrantyEnd);
            Add(NotificationType.LicenseExpiring, "ไลเซนส์ของ", asset.Id, asset.AssetCode, asset.LicenseExpiry);
            Add(NotificationType.MaintenanceDue, "ถึงกำหนดบำรุงรักษา", asset.Id, asset.AssetCode, asset.NextMaintenanceDate);
        }

        var overdue = await db.LoanRequests.AsNoTracking()
            .Where(l => l.Status == LoanStatus.Approved && l.DueDate < today && l.AssetId != null)
            .Select(l => new { l.Id, l.RequesterId, l.AssetId, l.DueDate, AssetCode = l.Asset!.AssetCode })
            .ToListAsync(ct);
        foreach (var loan in overdue)
        {
            var message = $"เลยกำหนดคืน {loan.AssetCode} (กำหนด {loan.DueDate:yyyy-MM-dd})";
            var key = $"LOAN_OVERDUE:{loan.Id}:{today:yyyy-MM-dd}";
            foreach (var userId in staffIds.Append(loan.RequesterId).Distinct())
            {
                var isStaff = staffIds.Contains(userId);
                // A borrower who is not on the team cannot open the staff asset page; send them to their own list.
                candidates.Add((userId, NotificationType.LoanOverdue, loan.AssetId, message,
                    isStaff ? $"/assets/{loan.AssetId}" : "/me", key, mailedIds.Contains(userId) || userId == loan.RequesterId));
            }
        }

        var keys = candidates.Select(c => c.Key).Distinct().ToList();
        // Two instances scanning at the same moment can both decide an alert is new; the unique index
        // (user_id, dedup_key) lets only one win. The loser reloads what exists and saves only what is still missing.
        for (var attempt = 0; ; attempt++)
        {
            var existing = (await db.Notifications.AsNoTracking()
                    .Where(n => n.DedupKey != null && keys.Contains(n.DedupKey))
                    .Select(n => new { n.UserId, n.DedupKey }).ToListAsync(ct))
                .Select(n => (n.UserId, n.DedupKey!)).ToHashSet();

            var created = 0;
            foreach (var c in candidates)
            {
                if (!existing.Add((c.UserId, c.Key)))
                {
                    continue;
                }

                notifications.StageForUser(c.UserId, c.Type, c.AssetId, c.Message, c.Link, c.Key, emailPending: c.Mail);
                created++;
            }

            try
            {
                await db.SaveChangesAsync(ct);
                return created;
            }
            catch (DbUpdateException ex) when (attempt < 2 && ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
            {
                db.ChangeTracker.Clear();
            }
        }

        void Add(NotificationType type, string label, Guid assetId, string code, DateOnly? target)
        {
            if (target is not { } date || date < today)
            {
                return;
            }

            var days = date.DayNumber - today.DayNumber;
            // The tightest threshold that still covers the days left: crossing 90 -> 30 -> 7 raises a new alert.
            var threshold = thresholds.Where(t => days <= t).DefaultIfEmpty(-1).Min();
            if (threshold < 0)
            {
                return;
            }

            var message = type == NotificationType.MaintenanceDue
                ? $"{label} {code} ใน {days} วัน ({date:yyyy-MM-dd})"
                : $"{label} {code} จะหมดอายุใน {days} วัน ({date:yyyy-MM-dd})";
            var key = $"{type}:{assetId}:{threshold}:{date:yyyy-MM-dd}";
            foreach (var userId in staffIds)
            {
                candidates.Add((userId, type, assetId, message, $"/assets/{assetId}", key, mailedIds.Contains(userId)));
            }
        }
    }

    public static async Task<TimeOnly> ReadRunTimeAsync(AppDbContext db, CancellationToken ct, TimeOnly? fallback = null)
    {
        var raw = await db.SystemSettings.AsNoTracking().Where(s => s.Key == RunTimeKey).Select(s => s.Value).SingleOrDefaultAsync(ct);
        return raw is not null && TimeOnly.TryParseExact(raw, "HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var t)
            ? t
            : fallback ?? DefaultRunTime;
    }

    public static async Task<DateOnly?> ReadLastRunAsync(AppDbContext db, CancellationToken ct)
    {
        var raw = await db.SystemSettings.AsNoTracking().Where(s => s.Key == LastRunKey).Select(s => s.Value).SingleOrDefaultAsync(ct);
        return raw is not null && DateOnly.TryParseExact(raw, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)
            ? d
            : null;
    }

    public static async Task WriteLastRunAsync(AppDbContext db, DateOnly date, CancellationToken ct)
    {
        var value = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var row = await db.SystemSettings.SingleOrDefaultAsync(s => s.Key == LastRunKey, ct);
        if (row is null)
        {
            db.SystemSettings.Add(new SystemSetting { Key = LastRunKey, Value = value });
        }
        else
        {
            row.Value = value;
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>"STAFF" = every admin and staff member is mailed (default); "ADMIN" = admins only.</summary>
    public static async Task<string> ReadRecipientRoleAsync(AppDbContext db, CancellationToken ct)
    {
        var raw = await db.SystemSettings.AsNoTracking().Where(s => s.Key == RecipientRoleKey).Select(s => s.Value).SingleOrDefaultAsync(ct);
        return raw is "ADMIN" ? "ADMIN" : "STAFF";
    }

    private Task<int[]> LoadThresholdsAsync(CancellationToken ct) => ReadThresholdsAsync(db, ct);

    public static async Task<int[]> ReadThresholdsAsync(AppDbContext db, CancellationToken ct)
    {
        var raw = await db.SystemSettings.AsNoTracking().Where(s => s.Key == ThresholdsKey).Select(s => s.Value).SingleOrDefaultAsync(ct);
        try
        {
            var parsed = raw is null ? null : JsonSerializer.Deserialize<int[]>(raw);
            return parsed is { Length: > 0 } && parsed.All(t => t is > 0 and <= 3650) ? parsed : DefaultThresholds;
        }
        catch (JsonException)
        {
            return DefaultThresholds;
        }
    }
}
