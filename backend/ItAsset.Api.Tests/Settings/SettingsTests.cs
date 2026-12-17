using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Alerts;
using ItAsset.Api.Modules.Settings;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Settings;

[Collection(ApiCollection.Name)]
public class SettingsTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task An_admin_reads_the_defaults_then_saves_new_thresholds_which_the_scan_uses_and_the_audit_records()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        var before = await (await admin.GetAsync("/api/v1/settings")).ReadJsonAsync<SettingsDto>();
        before.AlertThresholdsDays.Should().BeEquivalentTo(new[] { 90, 30, 7 });

        var response = await admin.PutAsJsonAsync("/api/v1/settings", new { alertThresholdsDays = new[] { 60, 14 } }, ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.ReadJsonAsync<SettingsDto>()).AlertThresholdsDays.Should().Equal(60, 14);
        (await factory.QueryAsync(db => db.SystemSettings.Single(s => s.Key == AlertScanService.ThresholdsKey).Value)).Should().Be("[60,14]");
        (await factory.QueryAsync(db => db.AuditLogs.Count(a => a.EntityType == "SystemSetting"))).Should().BeGreaterThan(0);
        (await (await admin.GetAsync("/api/v1/settings")).ReadJsonAsync<SettingsDto>()).AlertThresholdsDays.Should().Equal(60, 14);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("[0]")]
    [InlineData("[3651]")]
    [InlineData("[7,7]")]
    public async Task Invalid_thresholds_are_rejected(string json)
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var body = new StringContent($"{{\"alertThresholdsDays\":{json}}}", System.Text.Encoding.UTF8, "application/json");

        (await admin.PutAsync("/api/v1/settings", body)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Staff_and_users_cannot_read_or_change_settings()
    {
        foreach (var role in new[] { UserRole.Staff, UserRole.User })
        {
            var client = await factory.CreateClientAsAsync(role);
            (await client.GetAsync("/api/v1/settings")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await client.PutAsJsonAsync("/api/v1/settings", new { alertThresholdsDays = new[] { 5 } }, ApiJson.Options))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task A_demoted_admin_with_a_live_token_is_refused()
    {
        var user = await factory.CreateUserAsync(UserRole.Admin);
        var client = await factory.CreateClientForAsync(user);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.User)));

        (await client.GetAsync("/api/v1/settings")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Run_time_and_email_recipient_role_default_then_can_be_saved()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var before = await (await admin.GetAsync("/api/v1/settings")).ReadJsonAsync<SettingsDto>();
        before.AlertDailyRunTime.Should().Be("07:00");
        before.AlertEmailRecipientsRole.Should().Be("STAFF");

        var response = await admin.PutAsJsonAsync("/api/v1/settings",
            new { alertThresholdsDays = new[] { 30 }, alertDailyRunTime = "06:30", alertEmailRecipientsRole = "ADMIN" }, ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var after = await (await admin.GetAsync("/api/v1/settings")).ReadJsonAsync<SettingsDto>();
        after.AlertDailyRunTime.Should().Be("06:30");
        after.AlertEmailRecipientsRole.Should().Be("ADMIN");
        after.AlertThresholdsDays.Should().Equal(30);
    }

    [Theory]
    [InlineData("25:00", "STAFF")]
    [InlineData("7am", "STAFF")]
    [InlineData("07:00", "USER")]
    [InlineData("07:00", "")]
    public async Task Invalid_run_time_or_role_is_rejected(string time, string role)
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        var response = await admin.PutAsJsonAsync("/api/v1/settings",
            new { alertThresholdsDays = new[] { 30 }, alertDailyRunTime = time, alertEmailRecipientsRole = role }, ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
