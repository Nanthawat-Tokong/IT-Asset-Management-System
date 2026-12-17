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
        var pending = await db.Notifications.AsNoTracking().Where(n => n.EmailPending).OrderBy(n => n.CreatedAt).ToListAsync(ct);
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
                await SetPendingAsync(group.Select(n => n.Id).ToList(), false, ct);
                continue;
            }

            var candidates = group.Select(n => n.Id).ToArray();
            // Claim the rows before sending: if anything after the send fails, the email is never sent twice, and a
            // second instance running at the same moment finds nothing left to claim. A failed send gives them back.
            // RETURNING tells exactly which rows this run won, so the email lists only those, never a row that
            // another run claimed after this one read the pending list.
            var ids = await db.Database.SqlQuery<Guid>(
                    $"UPDATE notifications SET email_pending = false WHERE id = ANY({candidates}) AND email_pending RETURNING id AS \"Value\"")
                .ToListAsync(ct);
            if (ids.Count == 0)
            {
                continue;
            }

            var claimed = group.Where(n => ids.Contains(n.Id)).ToList();
            var body = new StringBuilder($"เรียน {user.FullName}\n\nรายการแจ้งเตือนทรัพย์สิน IT ประจำวันที่ {today:yyyy-MM-dd}\n\n");
            foreach (var n in claimed)
            {
                body.Append("- ").AppendLine(n.Message);
            }

            try
            {
                await email.SendAsync(user.Email, $"[IT Asset] แจ้งเตือน {claimed.Count} รายการ", body.ToString(), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Digest email failed for one recipient; it will be retried on the next run");
                await SetPendingAsync(ids, true, ct);
                continue;
            }
            catch (OperationCanceledException)
            {
                await SetPendingAsync(ids, true, CancellationToken.None);
                throw;
            }

            sent++;
        }

        return sent;
    }

    private Task<int> SetPendingAsync(List<Guid> ids, bool pending, CancellationToken ct) =>
        db.Notifications.Where(n => ids.Contains(n.Id)).ExecuteUpdateAsync(s => s.SetProperty(n => n.EmailPending, pending), ct);
}
