using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Notifications;

public sealed record NotificationDto(
    Guid Id,
    NotificationType Type,
    Guid? AssetId,
    string Message,
    string? Link,
    bool IsRead,
    DateTimeOffset CreatedAt);

public sealed record UnreadCountDto(int Count);

public sealed class NotificationService(AppDbContext db, StaffGuard guard, ICurrentUser currentUser)
{
    /// <summary>Adds an in-app notification for every active ADMIN/STAFF (except <paramref name="exceptUserId"/>). The caller saves.</summary>
    public async Task StageForStaffAsync(
        NotificationType type, Guid? assetId, string message, string? link, Guid? exceptUserId, CancellationToken ct)
    {
        var staffIds = await db.Users.AsNoTracking()
            .Where(u => u.IsActive && (u.Role == UserRole.Admin || u.Role == UserRole.Staff) && u.Id != exceptUserId)
            .Select(u => u.Id).ToListAsync(ct);
        foreach (var id in staffIds)
        {
            StageForUser(id, type, assetId, message, link);
        }
    }

    /// <summary>Adds one notification to the context. The caller saves, in the same transaction as the event.</summary>
    public Notification StageForUser(
        Guid userId, NotificationType type, Guid? assetId, string message, string? link, string? dedupKey = null, bool emailPending = false)
    {
        var notification = new Notification
        {
            UserId = userId,
            Type = type,
            AssetId = assetId,
            Message = message.Length > NotificationRules.MaxMessageLength ? message[..NotificationRules.MaxMessageLength] : message,
            Link = link,
            DedupKey = dedupKey,
            EmailPending = emailPending,
        };
        db.Notifications.Add(notification);
        return notification;
    }

    public async Task<PagedResult<NotificationDto>> ListMineAsync(bool unreadOnly, PageQuery page, CancellationToken ct)
    {
        var me = await guard.RequireActiveUserAsync(ct);
        var query = db.Notifications.AsNoTracking().Where(n => n.UserId == me.Id);
        if (unreadOnly)
        {
            query = query.Where(n => !n.IsRead);
        }

        return await query
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Select(n => new NotificationDto(n.Id, n.Type, n.AssetId, n.Message, n.Link, n.IsRead, n.CreatedAt))
            .ToPagedResultAsync(page, ct);
    }

    public async Task<UnreadCountDto> UnreadCountAsync(CancellationToken ct)
    {
        var me = await guard.RequireActiveUserAsync(ct);
        return new UnreadCountDto(await db.Notifications.CountAsync(n => n.UserId == me.Id && !n.IsRead, ct));
    }

    /// <summary>Someone else's notification answers 404, exactly like a missing one.</summary>
    public async Task MarkReadAsync(Guid id, CancellationToken ct)
    {
        var me = await guard.RequireActiveUserAsync(ct);
        var updated = await db.Notifications.Where(n => n.Id == id && n.UserId == me.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true), ct);
        if (updated == 0)
        {
            throw new NotFoundException();
        }
    }

    public async Task MarkAllReadAsync(CancellationToken ct)
    {
        var me = await guard.RequireActiveUserAsync(ct);
        await db.Notifications.Where(n => n.UserId == me.Id && !n.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true), ct);
    }

    internal Guid? CurrentUserId => currentUser.UserId;
}
