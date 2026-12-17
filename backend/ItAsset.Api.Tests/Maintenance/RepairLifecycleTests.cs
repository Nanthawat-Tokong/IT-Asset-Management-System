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
public class RepairLifecycleTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<(MaintenanceRecord Record, Asset Asset)> OpenRecordAsync(Action<Asset>? customize = null)
    {
        var reporter = await factory.CreateUserAsync(UserRole.Staff);
        var asset = await factory.Data.CreateAssetAsync(customize);
        var record = new MaintenanceRecord
        {
            AssetId = asset.Id,
            Kind = MaintenanceKind.Repair,
            Symptom = "เปิดไม่ติด",
            Status = MaintenanceStatus.Open,
            ReportedBy = reporter.Id,
            ReportedAt = factory.Clock.GetUtcNow(),
        };
        await factory.ExecuteAsync(async db =>
        {
            db.MaintenanceRecords.Add(record);
            await db.SaveChangesAsync();
        });
        return (record, asset);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid id, string action, object? body = null) =>
        client.PostAsJsonAsync($"/api/v1/maintenance/{id}/{action}", body ?? new { }, ApiJson.Options);

    private Task<MaintenanceRecord> RecordAsync(Guid id) =>
        factory.QueryAsync(db => db.MaintenanceRecords.AsNoTracking().Single(m => m.Id == id));

    private Task<Asset> AssetAsync(Guid id) => factory.QueryAsync(db => db.Assets.AsNoTracking().Single(a => a.Id == id));

    private async Task SetStatusAsync(Guid id, MaintenanceStatus status) =>
        await factory.ExecuteAsync(async db =>
            await db.MaintenanceRecords.Where(m => m.Id == id).ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, status)));

    private static async Task ShouldConflictAsync(HttpResponseMessage response, string detail)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be(detail);
    }

    [Theory]
    [InlineData(AssetStatus.Spare)]
    [InlineData(AssetStatus.InUse)]
    public async Task Start_takes_the_job_and_puts_the_asset_in_repair(AssetStatus before)
    {
        var (record, asset) = await OpenRecordAsync(a => a.Status = before);
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);

        (await PostAsync(client, record.Id, "start")).StatusCode.Should().Be(HttpStatusCode.OK);

        var stored = await RecordAsync(record.Id);
        stored.Status.Should().Be(MaintenanceStatus.InProgress);
        stored.AssignedTo.Should().Be(staff.Id);
        var updated = await AssetAsync(asset.Id);
        updated.Status.Should().Be(AssetStatus.Repair);
        updated.StatusBeforeRepair.Should().Be(before);
    }

    [Fact]
    public async Task Start_is_refused_when_the_asset_is_already_in_repair_or_the_job_is_not_open()
    {
        var (first, asset) = await OpenRecordAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        (await PostAsync(client, first.Id, "start")).EnsureSuccessStatusCode();

        await ShouldConflictAsync(await PostAsync(client, first.Id, "start"), Messages.InvalidRequestState);

        var second = new MaintenanceRecord
        {
            AssetId = asset.Id, Kind = MaintenanceKind.Repair, Symptom = "อีกงาน", Status = MaintenanceStatus.Open,
            ReportedBy = first.ReportedBy, ReportedAt = factory.Clock.GetUtcNow(),
        };
        await factory.ExecuteAsync(async db =>
        {
            db.MaintenanceRecords.Add(second);
            await db.SaveChangesAsync();
        });
        await ShouldConflictAsync(await PostAsync(client, second.Id, "start"), Messages.InvalidAssetState);
        (await AssetAsync(asset.Id)).StatusBeforeRepair.Should().Be(AssetStatus.Spare);
    }

    [Fact]
    public async Task Send_to_vendor_needs_a_job_in_progress_a_warranty_and_a_ticket_number()
    {
        var today = DateOnly.FromDateTime(factory.Clock.GetUtcNow().UtcDateTime);
        var (record, asset) = await OpenRecordAsync(a => a.WarrantyEnd = today.AddDays(30));
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        await ShouldConflictAsync(await PostAsync(client, record.Id, "send-to-vendor", new { vendorTicketNo = "T-1" }), Messages.InvalidRequestState);
        (await PostAsync(client, record.Id, "start")).EnsureSuccessStatusCode();
        (await PostAsync(client, record.Id, "send-to-vendor", new { vendorTicketNo = " " })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await PostAsync(client, record.Id, "send-to-vendor", new { vendorTicketNo = "T-1" })).StatusCode.Should().Be(HttpStatusCode.OK);

        var stored = await RecordAsync(record.Id);
        stored.Status.Should().Be(MaintenanceStatus.SentToVendor);
        stored.VendorTicketNo.Should().Be("T-1");
        (await AssetAsync(asset.Id)).Status.Should().Be(AssetStatus.Repair);
    }

    [Fact]
    public async Task Send_to_vendor_is_refused_outside_the_warranty()
    {
        var today = DateOnly.FromDateTime(factory.Clock.GetUtcNow().UtcDateTime);
        var (expired, _) = await OpenRecordAsync(a => a.WarrantyEnd = today.AddDays(-30));
        var (none, _) = await OpenRecordAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        foreach (var record in new[] { expired, none })
        {
            (await PostAsync(client, record.Id, "start")).EnsureSuccessStatusCode();
            await ShouldConflictAsync(await PostAsync(client, record.Id, "send-to-vendor", new { vendorTicketNo = "T-1" }), Messages.NotInWarranty);
        }
    }

    [Theory]
    [InlineData(MaintenanceStatus.InProgress, false)]
    [InlineData(MaintenanceStatus.SentToVendor, true)]
    public async Task Resolve_finishes_the_job_and_restores_the_status_before_repair(MaintenanceStatus from, bool _)
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var (record, asset) = await OpenRecordAsync(a =>
        {
            a.Status = AssetStatus.InUse;
            a.HolderUserId = holder.Id;
        });
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        (await PostAsync(client, record.Id, "start")).EnsureSuccessStatusCode();
        await SetStatusAsync(record.Id, from);

        var response = await PostAsync(client, record.Id, "resolve", new { resolution = "เปลี่ยนเมนบอร์ด", cost = 1500.50m });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var stored = await RecordAsync(record.Id);
        stored.Status.Should().Be(MaintenanceStatus.Resolved);
        stored.Resolution.Should().Be("เปลี่ยนเมนบอร์ด");
        stored.Cost.Should().Be(1500.50m);
        stored.ResolvedAt.Should().NotBeNull();
        var updated = await AssetAsync(asset.Id);
        updated.Status.Should().Be(AssetStatus.InUse);
        updated.StatusBeforeRepair.Should().BeNull();
        updated.HolderUserId.Should().Be(holder.Id);
    }

    [Fact]
    public async Task Resolve_validates_its_input_and_the_state()
    {
        var (record, _) = await OpenRecordAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        await ShouldConflictAsync(await PostAsync(client, record.Id, "resolve", new { resolution = "x" }), Messages.InvalidRequestState);
        (await PostAsync(client, record.Id, "start")).EnsureSuccessStatusCode();
        (await PostAsync(client, record.Id, "resolve", new { resolution = " " })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await PostAsync(client, record.Id, "resolve", new { resolution = "x", cost = -1 })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await PostAsync(client, record.Id, "resolve", new { resolution = "x", cost = 1.234m })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await RecordAsync(record.Id)).Status.Should().Be(MaintenanceStatus.InProgress);
    }

    [Fact]
    public async Task Cancel_of_an_open_job_leaves_the_asset_alone()
    {
        var (record, asset) = await OpenRecordAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        (await PostAsync(client, record.Id, "cancel", new { note = "แจ้งผิด" })).StatusCode.Should().Be(HttpStatusCode.OK);

        (await RecordAsync(record.Id)).Status.Should().Be(MaintenanceStatus.Cancelled);
        (await AssetAsync(asset.Id)).Status.Should().Be(AssetStatus.Spare);
    }

    [Fact]
    public async Task Cancel_of_a_started_job_restores_the_asset()
    {
        var (record, asset) = await OpenRecordAsync(a => a.Status = AssetStatus.InUse);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        (await PostAsync(client, record.Id, "start")).EnsureSuccessStatusCode();

        (await PostAsync(client, record.Id, "cancel")).StatusCode.Should().Be(HttpStatusCode.OK);

        var updated = await AssetAsync(asset.Id);
        updated.Status.Should().Be(AssetStatus.InUse);
        updated.StatusBeforeRepair.Should().BeNull();
    }

    [Theory]
    [InlineData(MaintenanceStatus.Resolved)]
    [InlineData(MaintenanceStatus.Cancelled)]
    public async Task A_finished_job_cannot_change_again(MaintenanceStatus status)
    {
        var (record, _) = await OpenRecordAsync();
        await SetStatusAsync(record.Id, status);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        await ShouldConflictAsync(await PostAsync(client, record.Id, "start"), Messages.InvalidRequestState);
        await ShouldConflictAsync(await PostAsync(client, record.Id, "cancel"), Messages.InvalidRequestState);
        await ShouldConflictAsync(await PostAsync(client, record.Id, "resolve", new { resolution = "x" }), Messages.InvalidRequestState);
    }

    [Fact]
    public async Task Unknown_jobs_are_not_found_and_users_are_forbidden()
    {
        var (record, _) = await OpenRecordAsync();
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var user = await factory.CreateClientAsAsync(UserRole.User);

        (await PostAsync(staff, Guid.NewGuid(), "start")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        foreach (var action in new[] { "start", "send-to-vendor", "resolve", "cancel" })
        {
            (await PostAsync(user, record.Id, action, new { vendorTicketNo = "T", resolution = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task Staff_demoted_after_sign_in_cannot_start_a_job()
    {
        var (record, asset) = await OpenRecordAsync();
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == staff.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.User)));

        (await PostAsync(client, record.Id, "start")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await AssetAsync(asset.Id)).Status.Should().Be(AssetStatus.Spare);
    }

    [Fact]
    public async Task Two_simultaneous_starts_succeed_once()
    {
        var (record, _) = await OpenRecordAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var responses = await Task.WhenAll(PostAsync(client, record.Id, "start"), PostAsync(client, record.Id, "start"));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).Should().Be(1);
    }
}
