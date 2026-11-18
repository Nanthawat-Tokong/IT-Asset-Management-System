using System.Text;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Alerts;

/// <summary>One email per recipient per run, listing the alerts not yet mailed. A failed send is retried on the next run.</summary>
public sealed class DigestService(AppDbContext db, IEmailSender email, TimeProvider timeProvider, ILogger<DigestService> logger)
{
    public async Task<int> SendPendingAsync(CancellationToken ct)
    {
        var pending = await db.Notifications.Where(n => n.EmailPending).OrderBy(n => n.CreatedAt).ToListAsync(ct);
        if (pending.Count == 0)
        {
            return 0;
        }

        var userIds = pending.Select(n => n.UserId).Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Email, u.IsActive, u.FullName }).ToDictionaryAsync(u => u.Id, ct);
        var today = BangkokTime.Today(timeProvider);

        var sent = 0;
        foreach (var group in pending.GroupBy(n => n.UserId))
        {
            var user = users[group.Key];
            if (!user.IsActive || string.IsNullOrWhiteSpace(user.Email))
            {
                // Nobody to mail: the in-app notification stays, but it is not retried every day.
                foreach (var n in group)
                {
                    n.EmailPending = false;
                }

                continue;
            }

            var body = new StringBuilder($"เรียน {user.FullName}\n\nรายการแจ้งเตือนทรัพย์สิน IT ประจำวันที่ {today:yyyy-MM-dd}\n\n");
            foreach (var n in group)
            {
                body.Append("- ").AppendLine(n.Message);
            }

            try
            {
                await email.SendAsync(user.Email, $"[IT Asset] แจ้งเตือน {group.Count()} รายการ", body.ToString(), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Digest email failed for one recipient; it will be retried on the next run");
                continue;
            }

            foreach (var n in group)
            {
                n.EmailPending = false;
            }

            sent++;
        }

        await db.SaveChangesAsync(ct);
        return sent;
    }
}
