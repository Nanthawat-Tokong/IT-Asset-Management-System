using ItAsset.Api.Infrastructure.Time;

namespace ItAsset.Api.Modules.Alerts;

public sealed class AlertWorkerOptions
{
    public const string Section = "Alerts";

    public bool WorkerEnabled { get; set; } = true;

    /// <summary>Hour of the day in Thai time.</summary>
    public int RunHour { get; set; } = 7;
}

/// <summary>Runs the scan and the digest every day at 07:00 Thai time.</summary>
public sealed class DailyAlertWorker(
    IServiceScopeFactory scopes,
    TimeProvider timeProvider,
    Microsoft.Extensions.Options.IOptions<AlertWorkerOptions> options,
    ILogger<DailyAlertWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.WorkerEnabled)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(DelayUntilNextRun(timeProvider.GetUtcNow(), options.Value.RunHour), timeProvider, stoppingToken);
                await RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Daily alert run failed; trying again tomorrow");
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
        }
    }

    public async Task RunOnceAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var created = await scope.ServiceProvider.GetRequiredService<AlertScanService>().RunAsync(ct);
        var mailed = await scope.ServiceProvider.GetRequiredService<DigestService>().SendPendingAsync(ct);
        logger.LogInformation("Daily alert run: {Created} new alerts, {Mailed} digest emails", created, mailed);
    }

    public static TimeSpan DelayUntilNextRun(DateTimeOffset now, int runHour)
    {
        var local = now.ToOffset(BangkokTime.Offset);
        var next = new DateTimeOffset(local.Year, local.Month, local.Day, runHour, 0, 0, BangkokTime.Offset);
        if (next <= local)
        {
            next = next.AddDays(1);
        }

        return next - local;
    }
}
