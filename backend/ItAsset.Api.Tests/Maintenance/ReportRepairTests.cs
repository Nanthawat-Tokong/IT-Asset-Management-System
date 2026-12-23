using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Maintenance;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Maintenance;

[Collection(ApiCollection.Name)]
public class ReportRepairTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static Task<HttpResponseMessage> ReportAsync(HttpClient client, Guid assetId, string symptom = "เปิดไม่ติด") =>
        client.PostAsJsonAsync("/api/v1/maintenance", new { assetId, symptom }, ApiJson.Options);

    private Task<List<MaintenanceRecord>> StoredAsync() =>
        factory.QueryAsync(db => db.MaintenanceRecords.AsNoTracking().ToList());

    private Task<Asset> HeldAssetAsync(User holder, Action<Asset>? customize = null) =>
        factory.Data.CreateAssetAsync(a =>
        {
            a.Status = AssetStatus.InUse;
            a.HolderUserId = holder.Id;
            customize?.Invoke(a);
        });

    [Fact]
    public async Task A_user_can_report_an_asset_they_hold()
    {
        var user = await factory.CreateUserAsync(UserRole.User);
        var asset = await HeldAssetAsync(user);
        var client = await factory.CreateClientForAsync(user);

        var response = await ReportAsync(client, asset.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var stored = (await StoredAsync()).Should().ContainSingle().Subject;
        stored.Kind.Should().Be(MaintenanceKind.Repair);
        stored.Status.Should().Be(MaintenanceStatus.Open);
        stored.ReportedBy.Should().Be(user.Id);
        stored.AssetId.Should().Be(asset.Id);
        (await factory.QueryAsync(db => db.Assets.AsNoTracking().Single(a => a.Id == asset.Id))).Status.Should().Be(AssetStatus.InUse);
    }

    [Fact]
    public async Task A_user_gets_the_same_not_found_for_someone_elses_and_missing_assets()
    {
        var user = await factory.CreateUserAsync(UserRole.User);
        var other = await factory.CreateUserAsync(UserRole.User);
        var theirs = await HeldAssetAsync(other);
        var spare = await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientForAsync(user);

        var a = await ReportAsync(client, theirs.Id);
        var b = await ReportAsync(client, Guid.NewGuid());
        var c = await ReportAsync(client, spare.Id);

        foreach (var response in new[] { a, b, c })
        {
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await response.ReadProblemAsync()).Detail.Should().Be(Messages.NotFound);
        }

        (await StoredAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Staff_can_report_any_asset()
    {
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        var asset = await factory.Data.CreateAssetAsync();

        (await ReportAsync(client, asset.Id)).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_disposed_asset_cannot_be_reported()
    {
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        var asset = await factory.Data.CreateAssetAsync(a => a.Status = AssetStatus.Disposed);

        var response = await ReportAsync(client, asset.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.AssetDisposedLocked);
    }

    [Fact]
    public async Task A_second_open_report_for_the_same_asset_is_refused()
    {
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        var asset = await factory.Data.CreateAssetAsync();
        (await ReportAsync(client, asset.Id)).EnsureSuccessStatusCode();

        var response = await ReportAsync(client, asset.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.Duplicate);
        (await StoredAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task Two_simultaneous_reports_create_one_record()
    {
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        var asset = await factory.Data.CreateAssetAsync();

        var responses = await Task.WhenAll(ReportAsync(client, asset.Id), ReportAsync(client, asset.Id));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(1);
        (await StoredAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task A_finished_report_does_not_block_a_new_one()
    {
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        var asset = await factory.Data.CreateAssetAsync();
        (await ReportAsync(client, asset.Id)).EnsureSuccessStatusCode();
        await factory.ExecuteAsync(async db =>
            await db.MaintenanceRecords.ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, MaintenanceStatus.Resolved)));

        (await ReportAsync(client, asset.Id)).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task The_symptom_is_required_and_limited()
    {
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        var asset = await factory.Data.CreateAssetAsync();

        (await ReportAsync(client, asset.Id, " ")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReportAsync(client, asset.Id, new string('ก', MaintenanceRules.MaxTextLength + 1))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_deactivated_user_with_a_live_token_cannot_report()
    {
        var user = await factory.CreateUserAsync(UserRole.User);
        var asset = await HeldAssetAsync(user);
        var client = await factory.CreateClientForAsync(user);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false)));

        (await ReportAsync(client, asset.Id)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Staff_lists_the_queue_and_an_asset_history()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var one = await factory.Data.CreateAssetAsync();
        var two = await factory.Data.CreateAssetAsync();
        await ReportAsync(staff, one.Id, "หนึ่ง");
        await ReportAsync(staff, two.Id, "สอง");
        await factory.ExecuteAsync(async db =>
            await db.MaintenanceRecords.Where(m => m.Symptom == "สอง").ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, MaintenanceStatus.Resolved)));

        var open = await (await staff.GetAsync("/api/v1/maintenance?status=OPEN")).ReadJsonAsync<PagedResult<MaintenanceDto>>();
        var all = await (await staff.GetAsync("/api/v1/maintenance")).ReadJsonAsync<PagedResult<MaintenanceDto>>();
        var forAsset = await (await staff.GetAsync($"/api/v1/assets/{one.Id}/maintenance")).ReadJsonAsync<PagedResult<MaintenanceDto>>();

        open.Items.Should().ContainSingle().Which.AssetCode.Should().Be(one.AssetCode);
        all.Total.Should().Be(2);
        forAsset.Items.Should().ContainSingle().Which.Symptom.Should().Be("หนึ่ง");
        (await staff.GetAsync("/api/v1/maintenance?status=NOPE")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task General_users_cannot_read_the_staff_lists()
    {
        var client = await factory.CreateClientAsAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync();

        (await client.GetAsync("/api/v1/maintenance")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await client.GetAsync($"/api/v1/assets/{asset.Id}/maintenance")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task My_maintenance_shows_my_reports_without_internal_fields()
    {
        var user = await factory.CreateUserAsync(UserRole.User);
        var other = await factory.CreateUserAsync(UserRole.User);
        var mine = await HeldAssetAsync(user);
        var theirs = await HeldAssetAsync(other);
        var client = await factory.CreateClientForAsync(user);
        var otherClient = await factory.CreateClientForAsync(other);
        await ReportAsync(client, mine.Id, "ของฉัน");
        await ReportAsync(otherClient, theirs.Id, "ของเขา");
        await factory.ExecuteAsync(async db =>
            await db.MaintenanceRecords.ExecuteUpdateAsync(s => s.SetProperty(m => m.Cost, 1234m).SetProperty(m => m.VendorTicketNo, "TICKET-9")));

        var response = await client.GetAsync("/api/v1/me/maintenance");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var text = await response.Content.ReadAsStringAsync();
        text.Should().Contain("ของฉัน").And.NotContain("ของเขา").And.NotContain("1234").And.NotContain("TICKET-9");
        text.Should().NotContainEquivalentOf("cost").And.NotContainEquivalentOf("vendorTicketNo");
    }

    [Fact]
    public async Task My_maintenance_includes_repairs_staff_opened_on_an_asset_I_hold()
    {
        var user = await factory.CreateUserAsync(UserRole.User);
        var mine = await HeldAssetAsync(user);
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        await ReportAsync(staff, mine.Id, "เจ้าหน้าที่พบว่าพัดลมเสีย");

        var text = await (await (await factory.CreateClientForAsync(user)).GetAsync("/api/v1/me/maintenance")).Content.ReadAsStringAsync();

        text.Should().Contain("เจ้าหน้าที่พบว่าพัดลมเสีย");
    }

    [Fact]
    public async Task A_license_key_written_in_the_symptom_is_masked_everywhere_it_is_kept()
    {
        const string key = "ABCDE-12345-FGHIJ-67890-KLMNO";
        var user = await factory.CreateUserAsync(UserRole.User);
        var asset = await HeldAssetAsync(user, a => a.LicenseKey = "ZZTOP-98765-ABCDE");
        var client = await factory.CreateClientForAsync(user);

        var response = await ReportAsync(client, asset.Id, $"โปรแกรมเปิดไม่ได้\nLicense Key: {key}\nรหัส ZZTOP-98765-ABCDE");

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await response.Content.ReadAsStringAsync()).Should().NotContain(key).And.NotContain("ZZTOP-98765-ABCDE");
        (await StoredAsync()).Single().Symptom.Should().NotContain(key).And.NotContain("ZZTOP-98765-ABCDE");
        var audit = await factory.QueryAsync(db => db.AuditLogs.AsNoTracking().ToList().Select(a => a.After ?? "").ToList());
        audit.Should().NotContain(a => a.Contains(key) || a.Contains("ZZTOP-98765-ABCDE"));
        var notes = await factory.QueryAsync(db => db.Notifications.AsNoTracking().Select(n => n.Message).ToList());
        notes.Should().NotContain(m => m.Contains(key) || m.Contains("ZZTOP-98765-ABCDE"));
    }

    [Fact]
    public async Task A_users_report_response_has_no_staff_only_fields()
    {
        var user = await factory.CreateUserAsync(UserRole.User);
        var asset = await HeldAssetAsync(user);
        var client = await factory.CreateClientForAsync(user);

        var body = await (await ReportAsync(client, asset.Id)).Content.ReadAsStringAsync();

        body.Should().NotContainEquivalentOf("cost").And.NotContainEquivalentOf("vendorTicketNo").And.NotContainEquivalentOf("contractNo");
        body.Should().Contain(asset.AssetCode);
    }
}
