using ItAsset.Api.Infrastructure.Http;

namespace ItAsset.Api.Modules.Notifications;

public static class NotificationEndpoints
{
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services)
    {
        services.AddScoped<NotificationService>();
        services.AddScoped<ItAsset.Api.Modules.Alerts.AlertScanService>();
        services.AddScoped<ItAsset.Api.Modules.Alerts.DigestService>();
        services.AddOptions<ItAsset.Api.Modules.Alerts.SmtpOptions>().BindConfiguration(ItAsset.Api.Modules.Alerts.SmtpOptions.Section);
        services.AddOptions<ItAsset.Api.Modules.Alerts.AlertWorkerOptions>().BindConfiguration(ItAsset.Api.Modules.Alerts.AlertWorkerOptions.Section);
        services.AddSingleton<ItAsset.Api.Modules.Alerts.IEmailSender>(sp =>
            string.IsNullOrWhiteSpace(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<ItAsset.Api.Modules.Alerts.SmtpOptions>>().Value.Host)
                ? ActivatorUtilities.CreateInstance<ItAsset.Api.Modules.Alerts.LogOnlyEmailSender>(sp)
                : ActivatorUtilities.CreateInstance<ItAsset.Api.Modules.Alerts.SmtpEmailSender>(sp));
        services.AddHostedService<ItAsset.Api.Modules.Alerts.DailyAlertWorker>();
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
