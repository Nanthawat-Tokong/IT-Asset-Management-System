using System.Text;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Time;
using ItAsset.Api.Modules.Line;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ItAsset.Api.Modules.Alerts;

/// <summary>
/// One digest per recipient per run, listing the alerts not yet sent: by e-mail, and to the person's linked LINE
/// account when LINE is enabled. A failed e-mail is retried on the next run; LINE is a second channel and its
/// failure never holds back or repeats the e-mail.
/// </summary>
public sealed class DigestService(
    AppDbContext db, IEmailSender email, ILineMessenger line, IOptions<LineOptions> lineOptions, TimeProvider timeProvider,
    ILogger<DigestService> logger)
{
    public async Task<int> SendPendingAsync(CancellationToken ct)
    {
        var pending = await db.Notifications.AsNoTracking().Where(n => n.EmailPending).OrderBy(n => n.CreatedAt).ToListAsync(ct);
        if (pending.Count == 0)
        {
            return 0;
        }

        var useLine = lineOptions.Value.Enabled;
        var userIds = pending.Select(n => n.UserId).Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Email, u.IsActive, u.FullName, u.LineUserId }).ToDictionaryAsync(u => u.Id, ct);
        var today = BangkokTime.Today(timeProvider);

        var sent = 0;
        foreach (var group in pending.GroupBy(n => n.UserId))
        {
            var user = users[group.Key];
            var hasEmail = !string.IsNullOrWhiteSpace(user.Email);
            var lineUserId = useLine ? user.LineUserId : null;
            if (!user.IsActive || (!hasEmail && lineUserId is null))
            {
                // Nobody to send to: the in-app notification stays, but it is not retried every day.
                await SetPendingAsync(group.Select(n => n.Id).ToList(), false, ct);
                continue;
            }

            var candidates = group.Select(n => n.Id).ToArray();
            // Claim the rows before sending: if anything after the send fails, the digest is never sent twice, and a
            // second instance running at the same moment finds nothing left to claim. A failed send gives them back.
            // RETURNING tells exactly which rows this run won, so the digest lists only those, never a row that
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

            if (hasEmail && !await TrySendAsync(() => email.SendAsync(user.Email!, $"[IT Asset] แจ้งเตือน {claimed.Count} รายการ", body.ToString(), ct), ids))
            {
                // Retried whole on the next run, LINE included, so LINE is not sent now.
                continue;
            }

            if (lineUserId is not null)
            {
                var text = $"[IT Asset] แจ้งเตือน {claimed.Count} รายการ ({today:yyyy-MM-dd})\n" +
                           string.Join("\n", claimed.Select(n => "- " + n.Message));
                if (hasEmail)
                {
                    try
                    {
                        await line.PushAsync(lineUserId, text, ct);
                    }
                    catch (LineDeliveryException ex)
                    {
                        logger.LogWarning(ex, "Digest reached e-mail but not LINE for one recipient");
                    }
                }
                else if (!await TrySendAsync(() => line.PushAsync(lineUserId, text, ct), ids))
                {
                    continue;
                }
            }

            sent++;
        }

        return sent;
    }

    /// <summary>Sends; on failure gives the claimed rows back for the next run and returns false.</summary>
    private async Task<bool> TrySendAsync(Func<Task> send, List<Guid> ids)
    {
        try
        {
            await send();
            return true;
        }
        catch (OperationCanceledException)
        {
            await SetPendingAsync(ids, true, CancellationToken.None);
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Digest delivery failed for one recipient; it will be retried on the next run");
            await SetPendingAsync(ids, true, CancellationToken.None);
            return false;
        }
    }

    private Task<int> SetPendingAsync(List<Guid> ids, bool pending, CancellationToken ct) =>
        db.Notifications.Where(n => ids.Contains(n.Id)).ExecuteUpdateAsync(s => s.SetProperty(n => n.EmailPending, pending), ct);
}
