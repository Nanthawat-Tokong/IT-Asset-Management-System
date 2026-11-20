using ItAsset.Api.Modules.Alerts;
using ItAsset.Api.Modules.Notifications;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ItAsset.Api.Tests.Alerts;

[Collection(ApiCollection.Name)]
public class DailyRunTests(ApiFactory factory) : IAsyncLifetime
{
    private static readonly TimeOnly Seven = new(7, 0);

    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        factory.Clock.Now = new DateTimeOffset(2026, 11, 18, 1, 0, 0, TimeSpan.Zero); // 08:00 in Bangkok
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DailyAlertWorker Worker() => new(
        factory.Services.GetRequiredService<IServiceScopeFactory>(), factory.Clock,
        Options.Create(new AlertWorkerOptions()), NullLogger<DailyAlertWorker>.Instance);

    [Fact]
    public void A_missed_run_is_made_up_as_soon_as_the_app_is_up()
    {
        var eightAm = DateTimeOffset.Parse("2026-11-18T01:00:00Z");
        DailyAlertWorker.DelayUntilDue(eightAm, Seven, new DateOnly(2026, 11, 17)).Should().Be(TimeSpan.Zero);
        DailyAlertWorker.DelayUntilDue(eightAm, Seven, null).Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void Nothing_is_made_up_when_today_has_already_run_or_the_time_has_not_come()
    {
        var eightAm = DateTimeOffset.Parse("2026-11-18T01:00:00Z");
        DailyAlertWorker.DelayUntilDue(eightAm, Seven, new DateOnly(2026, 11, 18)).Should().Be(TimeSpan.FromHours(23));
        var sixAm = DateTimeOffset.Parse("2026-11-17T23:00:00Z");
        DailyAlertWorker.DelayUntilDue(sixAm, Seven, new DateOnly(2026, 11, 17)).Should().Be(TimeSpan.FromHours(1));
    }

    [Fact]
    public async Task A_finished_run_records_its_date_so_a_restart_does_not_repeat_it()
    {
        await Worker().RunOnceAsync(CancellationToken.None);

        (await factory.QueryAsync(db => db.SystemSettings.Where(s => s.Key == AlertScanService.LastRunKey).Select(s => s.Value).Single()))
            .Should().Be("2026-11-18");
        await using var scope = factory.Services.CreateAsyncScope();
        (await AlertScanService.ReadLastRunAsync(scope.ServiceProvider.GetRequiredService<ItAsset.Api.Infrastructure.Persistence.AppDbContext>(), CancellationToken.None))
            .Should().Be(new DateOnly(2026, 11, 18));
    }

    [Fact]
    public async Task The_email_flag_is_cleared_before_sending_so_a_failed_save_cannot_cause_a_second_email()
    {
        var user = await factory.CreateUserAsync(UserRole.Staff);
        await factory.ExecuteAsync(async db =>
        {
            await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Email, "a@example.test"));
            db.Notifications.Add(new Notification { UserId = user.Id, Type = NotificationType.WarrantyExpiring, Message = "m", EmailPending = true });
            await db.SaveChangesAsync();
        });
        var pendingWhileSending = -1;
        factory.Mail.OnSend = async () => pendingWhileSending = await factory.QueryAsync(db => db.Notifications.Count(n => n.EmailPending));

        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DigestService>().SendPendingAsync(CancellationToken.None);

        pendingWhileSending.Should().Be(0);
        factory.Mail.Sent.Should().HaveCount(1);
    }

    [Fact]
    public async Task Two_instances_running_at_once_send_each_email_once_and_do_not_fail()
    {
        var user = await factory.CreateUserAsync(UserRole.Staff);
        await factory.ExecuteAsync(async db =>
        {
            await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Email, "a@example.test"));
            db.Notifications.Add(new Notification { UserId = user.Id, Type = NotificationType.WarrantyExpiring, Message = "m", EmailPending = true });
            await db.SaveChangesAsync();
        });
        factory.Mail.OnSend = () => Task.Delay(300);

        var first = Worker();
        var second = Worker();
        await Task.WhenAll(first.RunOnceAsync(CancellationToken.None), second.RunOnceAsync(CancellationToken.None));

        factory.Mail.Sent.Should().HaveCount(1);
    }

    [Fact]
    public async Task A_digest_lists_only_the_alerts_it_claimed_when_another_run_took_some_first()
    {
        var user = await factory.CreateUserAsync(UserRole.Staff);
        Guid stolen = Guid.Empty;
        await factory.ExecuteAsync(async db =>
        {
            await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Email, "a@example.test"));
            var mine = new Notification { UserId = user.Id, Type = NotificationType.WarrantyExpiring, Message = "kept-by-this-run", EmailPending = true };
            var theirs = new Notification { UserId = user.Id, Type = NotificationType.WarrantyExpiring, Message = "taken-by-another-run", EmailPending = true };
            db.Notifications.AddRange(mine, theirs);
            await db.SaveChangesAsync();
            stolen = theirs.Id;
        });

        // Another run claims one row between this digest reading the pending rows and claiming them.
        var options = new DbContextOptionsBuilder<ItAsset.Api.Infrastructure.Persistence.AppDbContext>()
            .UseNpgsql(factory.ConnectionString)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(new BeforeFirstUpdate(() => factory.ExecuteAsync(db =>
                db.Notifications.Where(n => n.Id == stolen).ExecuteUpdateAsync(s => s.SetProperty(n => n.EmailPending, false)))))
            .Options;
        await using var context = new ItAsset.Api.Infrastructure.Persistence.AppDbContext(options);
        var digest = new DigestService(context, factory.Mail, factory.Line, Options.Create(new ItAsset.Api.Modules.Line.LineOptions()), factory.Clock, NullLogger<DigestService>.Instance);

        (await digest.SendPendingAsync(CancellationToken.None)).Should().Be(1);

        var body = factory.Mail.Sent.Should().ContainSingle().Subject.Body;
        body.Should().Contain("kept-by-this-run").And.NotContain("taken-by-another-run");
        factory.Mail.Sent.Single().Subject.Should().Contain("1 รายการ");
    }

    /// <summary>Runs an action once, just before the first UPDATE this context sends.</summary>
    private sealed class BeforeFirstUpdate(Func<Task> action) : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        private bool _done;

        public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result, CancellationToken cancellationToken = default)
        {
            await RunOnceBeforeUpdateAsync(command);
            return result;
        }

        public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> NonQueryExecutingAsync(
            System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await RunOnceBeforeUpdateAsync(command);
            return result;
        }

        private async Task RunOnceBeforeUpdateAsync(System.Data.Common.DbCommand command)
        {
            if (!_done && command.CommandText.TrimStart().StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase))
            {
                _done = true;
                await action();
            }
        }
    }

    [Fact]
    public async Task A_run_that_gets_the_lock_after_another_finished_today_does_nothing()
    {
        var user = await factory.CreateUserAsync(UserRole.Staff);
        await factory.ExecuteAsync(async db =>
        {
            await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Email, "a@example.test"));
            await AlertScanService.WriteLastRunAsync(db, new DateOnly(2026, 11, 18), CancellationToken.None);
            db.Notifications.Add(new Notification { UserId = user.Id, Type = NotificationType.WarrantyExpiring, Message = "m", EmailPending = true });
            await db.SaveChangesAsync();
        });

        // It decided to run before the other instance finished, then waited for the lock: today is already done.
        (await Worker().RunOnceAsync(CancellationToken.None)).Should().BeTrue();

        factory.Mail.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_scan_that_loses_a_race_on_the_unique_index_keeps_the_winners_alerts_and_does_not_throw()
    {
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        await factory.Data.CreateAssetAsync(a => a.WarrantyEnd = new DateOnly(2026, 11, 25));

        await using var a = factory.Services.CreateAsyncScope();
        await using var b = factory.Services.CreateAsyncScope();
        var results = await Task.WhenAll(
            a.ServiceProvider.GetRequiredService<AlertScanService>().RunAsync(CancellationToken.None),
            b.ServiceProvider.GetRequiredService<AlertScanService>().RunAsync(CancellationToken.None));

        results.Sum().Should().Be(1);
        (await factory.QueryAsync(db => db.Notifications.Count(n => n.UserId == staff.Id && n.Type == NotificationType.WarrantyExpiring))).Should().Be(1);
    }
}
