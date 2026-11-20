using Microsoft.EntityFrameworkCore;
using ItAsset.Api.Infrastructure.Time;

namespace ItAsset.Api.Modules.Alerts;

public sealed class AlertWorkerOptions
{
    public const string Section = "Alerts";

    public bool WorkerEnabled { get; set; } = true;

    /// <summary>Hour of the day in Thai time.</summary>
    public int RunHour { get; set; } = 7;
}

/// <summary>Runs the scan and the digest every day at the configured Thai time, and makes up a missed run after a restart.</summary>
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
                var delay = DelayUntilDue(timeProvider.GetUtcNow(), runTime, await ReadLastRunAsync(stoppingToken));
                if (delay > RecheckEvery)
                {
                    // Wake up now and then so a changed run time takes effect without a restart.
                    await Task.Delay(RecheckEvery, timeProvider, stoppingToken);
                    continue;
                }

                await Task.Delay(delay, timeProvider, stoppingToken);
                if (!await RunOnceAsync(stoppingToken))
                {
                    // Another instance is running it right now; look again later instead of spinning.
                    await Task.Delay(RecheckEvery, timeProvider, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Daily alert run failed; trying again in a few minutes");
                await Task.Delay(RecheckEvery, timeProvider, stoppingToken);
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

    private async Task<DateOnly?> ReadLastRunAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await AlertScanService.ReadLastRunAsync(scope.ServiceProvider.GetRequiredService<ItAsset.Api.Infrastructure.Persistence.AppDbContext>(), ct);
    }

    /// <summary>Arbitrary constant shared by every instance: whoever holds it is the one running today's alerts.</summary>
    private const long AdvisoryLockKey = 0x1747_A1E27;

    /// <summary>Returns false when another instance already holds the run (nothing was done here).</summary>
    public async Task<bool> RunOnceAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ItAsset.Api.Infrastructure.Persistence.AppDbContext>();
        // Advisory locks belong to a connection, so keep this one open for the whole run.
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            var got = await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({AdvisoryLockKey}) AS \"Value\"").SingleAsync(ct);
            if (!got)
            {
                return false;
            }

            try
            {
                var today = BangkokTime.Today(timeProvider);
                // This instance decided to run before it had the lock; another one may have finished today's run
                // while it waited. Today is then done: report success so the caller waits for tomorrow.
                if (await AlertScanService.ReadLastRunAsync(db, ct) == today)
                {
                    return true;
                }

                var created = await scope.ServiceProvider.GetRequiredService<AlertScanService>().RunAsync(ct);
                var mailed = await scope.ServiceProvider.GetRequiredService<DigestService>().SendPendingAsync(ct);
                await AlertScanService.WriteLastRunAsync(db, today, ct);
                logger.LogInformation("Daily alert run: {Created} new alerts, {Mailed} digest emails", created, mailed);
                return true;
            }
            finally
            {
                await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({AdvisoryLockKey})", CancellationToken.None);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    /// <summary>
    /// How long to wait before the next run. Zero when today's run time has passed and today has not run yet,
    /// which makes up a run missed because the app was down at that time.
    /// </summary>
    public static TimeSpan DelayUntilDue(DateTimeOffset now, TimeOnly runTime, DateOnly? lastRunDate)
    {
        var local = now.ToOffset(BangkokTime.Offset);
        var today = DateOnly.FromDateTime(local.DateTime);
        if (TimeOnly.FromDateTime(local.DateTime) >= runTime && lastRunDate != today)
        {
            return TimeSpan.Zero;
        }

        return DelayUntilNextRun(now, runTime);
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
