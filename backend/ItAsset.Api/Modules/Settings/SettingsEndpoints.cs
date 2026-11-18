using System.Text.Json;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Alerts;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Settings;

public sealed record SettingsDto(int[] AlertThresholdsDays);

public sealed record SaveSettingsRequest(int[]? AlertThresholdsDays);

/// <summary>System settings (admin only). The scan reads the same key, so a saved value takes effect on the next run.</summary>
public sealed class SettingsService(AppDbContext db, StaffGuard guard)
{
    private const int MaxThresholds = 10;

    public async Task<SettingsDto> GetAsync(CancellationToken ct)
    {
        await RequireAdminAsync(ct);
        return await ReadAsync(ct);
    }

    public async Task<SettingsDto> SaveAsync(SaveSettingsRequest request, CancellationToken ct)
    {
        await RequireAdminAsync(ct);
        var days = request.AlertThresholdsDays;
        if (days is not { Length: > 0 and <= MaxThresholds } || days.Any(d => d is <= 0 or > 3650) || days.Distinct().Count() != days.Length)
        {
            throw new ValidationFailedException("alertThresholdsDays", "ระบุจำนวนวัน 1–3650 ไม่ซ้ำกัน (สูงสุด 10 ค่า)");
        }

        var value = JsonSerializer.Serialize(days.OrderByDescending(d => d).ToArray());
        var row = await db.SystemSettings.SingleOrDefaultAsync(s => s.Key == AlertScanService.ThresholdsKey, ct);
        if (row is null)
        {
            db.SystemSettings.Add(new SystemSetting { Key = AlertScanService.ThresholdsKey, Value = value });
        }
        else
        {
            row.Value = value;
        }

        await db.SaveChangesAsync(ct);
        return await ReadAsync(ct);
    }

    private async Task RequireAdminAsync(CancellationToken ct)
    {
        if ((await guard.RequireAsync(ct)).Role != UserRole.Admin)
        {
            throw new ForbiddenException();
        }
    }

    private async Task<SettingsDto> ReadAsync(CancellationToken ct) =>
        new(await AlertScanService.ReadThresholdsAsync(db, ct));
}

public static class SettingsEndpoints
{
    public static IServiceCollection AddSettingsModule(this IServiceCollection services) =>
        services.AddScoped<SettingsService>();

    public static RouteGroupBuilder MapSettingsEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/settings").WithTags("Settings").RequireAuthorization(Policies.Admin);
        group.MapGet("/", async (SettingsService settings, CancellationToken ct) => Results.Ok(await settings.GetAsync(ct)));
        group.MapPut("/", async (SaveSettingsRequest request, SettingsService settings, CancellationToken ct) =>
            Results.Ok(await settings.SaveAsync(request, ct)));
        return api;
    }
}
