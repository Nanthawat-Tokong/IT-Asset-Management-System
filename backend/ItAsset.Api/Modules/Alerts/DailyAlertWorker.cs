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
                var runTime = await ReadRunTimeAsync(stoppingToken);
                var delay = DelayUntilNextRun(timeProvider.GetUtcNow(), runTime);
                if (delay > RecheckEvery)
                {
                    // Wake up now and then so a changed run time takes effect without a restart.
                    await Task.Delay(RecheckEvery, timeProvider, stoppingToken);
                    continue;
                }

                await Task.Delay(delay, timeProvider, stoppingToken);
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

    private static readonly TimeSpan RecheckEvery = TimeSpan.FromMinutes(15);

    private async Task<TimeOnly> ReadRunTimeAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            return await AlertScanService.ReadRunTimeAsync(scope.ServiceProvider.GetRequiredService<ItAsset.Api.Infrastructure.Persistence.AppDbContext>(), ct,
                new TimeOnly(Math.Clamp(options.Value.RunHour, 0, 23), 0));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not read the alert run time setting; using the configured hour");
            return new TimeOnly(Math.Clamp(options.Value.RunHour, 0, 23), 0);
        }
    }

    public async Task RunOnceAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var created = await scope.ServiceProvider.GetRequiredService<AlertScanService>().RunAsync(ct);
        var mailed = await scope.ServiceProvider.GetRequiredService<DigestService>().SendPendingAsync(ct);
        logger.LogInformation("Daily alert run: {Created} new alerts, {Mailed} digest emails", created, mailed);
    }

    public static TimeSpan DelayUntilNextRun(DateTimeOffset now, int runHour) => DelayUntilNextRun(now, new TimeOnly(runHour, 0));

    public static TimeSpan DelayUntilNextRun(DateTimeOffset now, TimeOnly runTime)
    {
        var local = now.ToOffset(BangkokTime.Offset);
        var next = new DateTimeOffset(local.Year, local.Month, local.Day, runTime.Hour, runTime.Minute, 0, BangkokTime.Offset);
        if (next <= local)
        {
            next = next.AddDays(1);
        }

        return next - local;
    }
}
