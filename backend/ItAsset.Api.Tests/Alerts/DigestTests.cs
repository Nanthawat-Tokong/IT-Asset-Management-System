using ItAsset.Api.Modules.Alerts;
using ItAsset.Api.Modules.Notifications;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ItAsset.Api.Tests.Alerts;

[Collection(ApiCollection.Name)]
public class DigestTests(ApiFactory factory) : IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        factory.Clock.Now = new DateTimeOffset(2026, 11, 18, 0, 30, 0, TimeSpan.Zero);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<int> SendAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DigestService>().SendPendingAsync(CancellationToken.None);
    }

    private async Task AddPendingAsync(Guid userId, string message)
    {
        await factory.ExecuteAsync(async db =>
        {
            db.Notifications.Add(new Notification { UserId = userId, Type = NotificationType.WarrantyExpiring, Message = message, EmailPending = true });
            await db.SaveChangesAsync();
        });
    }

    private async Task<User> UserWithEmailAsync(UserRole role, string? email, bool active = true)
    {
        var user = await factory.CreateUserAsync(role, isActive: active);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Email, email)));
        return user;
    }

    [Fact]
    public async Task One_email_per_recipient_lists_every_new_alert_and_is_not_sent_twice()
    {
        var a = await UserWithEmailAsync(UserRole.Staff, "a@example.test");
        var b = await UserWithEmailAsync(UserRole.Admin, "b@example.test");
        await AddPendingAsync(a.Id, "ประกัน IT-000001");
        await AddPendingAsync(a.Id, "ไลเซนส์ IT-000002");
        await AddPendingAsync(b.Id, "ประกัน IT-000001");

        (await SendAsync()).Should().Be(2);

        factory.Mail.Sent.Should().HaveCount(2);
        var mailA = factory.Mail.Sent.Single(m => m.To == "a@example.test");
        mailA.Body.Should().Contain("ประกัน IT-000001").And.Contain("ไลเซนส์ IT-000002");
        (await SendAsync()).Should().Be(0);
        factory.Mail.Sent.Should().HaveCount(2);
    }

    [Fact]
    public async Task Nothing_is_sent_when_nothing_is_new()
    {
        await UserWithEmailAsync(UserRole.Staff, "a@example.test");

        (await SendAsync()).Should().Be(0);
        factory.Mail.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_failed_send_keeps_the_alerts_pending_for_the_next_run()
    {
        var a = await UserWithEmailAsync(UserRole.Staff, "a@example.test");
        await AddPendingAsync(a.Id, "ประกัน");
        factory.Mail.Fail = true;

        (await SendAsync()).Should().Be(0);
        (await factory.QueryAsync(db => db.Notifications.Count(n => n.EmailPending))).Should().Be(1);

        factory.Mail.Fail = false;
        (await SendAsync()).Should().Be(1);
        (await factory.QueryAsync(db => db.Notifications.Count(n => n.EmailPending))).Should().Be(0);
    }

    [Fact]
    public async Task Recipients_without_an_address_or_deactivated_are_skipped_without_blocking_others()
    {
        var noEmail = await UserWithEmailAsync(UserRole.Staff, null);
        var inactive = await UserWithEmailAsync(UserRole.Staff, "x@example.test", active: false);
        var ok = await UserWithEmailAsync(UserRole.Staff, "ok@example.test");
        await AddPendingAsync(noEmail.Id, "1");
        await AddPendingAsync(inactive.Id, "2");
        await AddPendingAsync(ok.Id, "3");

        (await SendAsync()).Should().Be(1);

        factory.Mail.Sent.Should().ContainSingle().Which.To.Should().Be("ok@example.test");
        (await factory.QueryAsync(db => db.Notifications.Count(n => n.EmailPending))).Should().Be(0);
    }

    [Fact]
    public void The_worker_waits_until_the_next_seven_oclock_in_Thai_time()
    {
        var now = DateTimeOffset.Parse("2026-11-17T23:00:00Z"); // 06:00 in Bangkok
        DailyAlertWorker.DelayUntilNextRun(now, 7).Should().Be(TimeSpan.FromHours(1));
        DailyAlertWorker.DelayUntilNextRun(now.AddHours(1), 7).Should().Be(TimeSpan.FromHours(24));
        DailyAlertWorker.DelayUntilNextRun(now.AddHours(2), 7).Should().Be(TimeSpan.FromHours(23));
    }

    [Fact]
    public void The_run_time_can_be_any_minute_of_the_day()
    {
        var now = DateTimeOffset.Parse("2026-11-17T23:00:00Z"); // 06:00 in Bangkok
        DailyAlertWorker.DelayUntilNextRun(now, new TimeOnly(6, 30)).Should().Be(TimeSpan.FromMinutes(30));
        DailyAlertWorker.DelayUntilNextRun(now, new TimeOnly(5, 45)).Should().Be(TimeSpan.FromMinutes(23 * 60 + 45));
    }

    [Fact]
    public async Task The_worker_reads_the_run_time_setting_and_falls_back_to_the_default_when_it_is_bad()
    {
        (await ReadRunTimeAsync()).Should().Be(new TimeOnly(7, 0));
        await SetRunTimeAsync("06:30");
        (await ReadRunTimeAsync()).Should().Be(new TimeOnly(6, 30));
        await SetRunTimeAsync("not a time");
        (await ReadRunTimeAsync()).Should().Be(new TimeOnly(7, 0));
    }

    private Task SetRunTimeAsync(string value) => factory.ExecuteAsync(async db =>
    {
        var row = await db.SystemSettings.SingleOrDefaultAsync(s => s.Key == AlertScanService.RunTimeKey);
        if (row is null)
        {
            db.SystemSettings.Add(new SystemSetting { Key = AlertScanService.RunTimeKey, Value = value });
        }
        else
        {
            row.Value = value;
        }

        await db.SaveChangesAsync();
    });

    private Task<TimeOnly> ReadRunTimeAsync() => factory.QueryAsync(db => AlertScanService.ReadRunTimeAsync(db, CancellationToken.None).GetAwaiter().GetResult());

    [Fact]
    public void Smtp_can_use_TLS_and_a_login_from_configuration()
    {
        using var plain = new System.Net.Mail.SmtpClient();
        SmtpEmailSender.Configure(plain, new SmtpOptions { Host = "mail.example.test", Port = 587, EnableSsl = true, Username = "u", Password = "p" });
        plain.EnableSsl.Should().BeTrue();
        plain.Host.Should().Be("mail.example.test");
        plain.Port.Should().Be(587);
        plain.Credentials.Should().NotBeNull();

        using var anonymous = new System.Net.Mail.SmtpClient();
        SmtpEmailSender.Configure(anonymous, new SmtpOptions { Host = "localhost", Port = 1025 });
        anonymous.EnableSsl.Should().BeFalse();
        anonymous.Credentials.Should().BeNull();
    }

    [Fact]
    public void A_login_without_TLS_is_refused_so_the_password_never_crosses_the_network_in_clear()
    {
        using var client = new System.Net.Mail.SmtpClient();

        var act = () => SmtpEmailSender.Configure(client, new SmtpOptions { Host = "mail.example.test", Username = "u", Password = "p", EnableSsl = false });

        act.Should().Throw<InvalidOperationException>();
    }
}
