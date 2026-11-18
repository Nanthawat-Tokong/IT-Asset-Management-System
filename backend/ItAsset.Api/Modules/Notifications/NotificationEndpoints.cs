using ItAsset.Api.Infrastructure.Http;

namespace ItAsset.Api.Modules.Notifications;

public static class NotificationEndpoints
{
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services)
    {
        services.AddScoped<NotificationService>();
        return services;
    }

    // Any signed-in role: everyone has their own notifications. The service checks the account is still active.
    public static RouteGroupBuilder MapNotificationEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/notifications").WithTags("Notifications").RequireAuthorization();

        group.MapGet("/", async (bool? unreadOnly, [AsParameters] PageQuery page, NotificationService notifications, CancellationToken ct) =>
            Results.Ok(await notifications.ListMineAsync(unreadOnly ?? false, page, ct)));

        group.MapGet("/unread-count", async (NotificationService notifications, CancellationToken ct) =>
            Results.Ok(await notifications.UnreadCountAsync(ct)));

        group.MapPost("/{id:guid}/read", async (Guid id, NotificationService notifications, CancellationToken ct) =>
        {
            await notifications.MarkReadAsync(id, ct);
            return Results.NoContent();
        });

        group.MapPost("/read-all", async (NotificationService notifications, CancellationToken ct) =>
        {
            await notifications.MarkAllReadAsync(ct);
            return Results.NoContent();
        });

        return api;
    }
}
