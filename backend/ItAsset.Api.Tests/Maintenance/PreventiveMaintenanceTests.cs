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
public class PreventiveMaintenanceTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private DateOnly Today => DateOnly.FromDateTime(factory.Clock.GetUtcNow().ToOffset(TimeSpan.FromHours(7)).DateTime);

    private async Task<Asset> AssetWithIntervalAsync(int? months, Action<Asset>? customize = null)
    {
        var category = await factory.Data.CreateCategoryAsync("PM", usefulLifeYears: 5);
        await factory.ExecuteAsync(async db =>
            await db.AssetCategories.Where(c => c.Id == category.Id).ExecuteUpdateAsync(s => s.SetProperty(c => c.MaintenanceIntervalMonths, months)));
        return await factory.Data.CreateAssetAsync(a =>
        {
            a.CategoryId = category.Id;
            customize?.Invoke(a);
        });
    }

    private static Task<HttpResponseMessage> PreventiveAsync(HttpClient client, Guid assetId, DateOnly performedOn, string? note = null, decimal? cost = null) =>
        client.PostAsJsonAsync("/api/v1/maintenance/preventive", new { assetId, performedOn, note, cost }, ApiJson.Options);

    private Task<Asset> StoredAsync(Guid id) => factory.QueryAsync(db => db.Assets.AsNoTracking().Single(a => a.Id == id));

    [Fact]
    public async Task Records_a_finished_job_and_schedules_the_next_one()
    {
        var asset = await AssetWithIntervalAsync(6, a => a.Status = AssetStatus.InUse);
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);
        var performed = Today.AddDays(-1);

        var response = await PreventiveAsync(client, asset.Id, performed, "ทำความสะอาด", 300m);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var record = await factory.QueryAsync(db => db.MaintenanceRecords.AsNoTracking().Single());
        record.Kind.Should().Be(MaintenanceKind.Preventive);
        record.Status.Should().Be(MaintenanceStatus.Resolved);
        record.Symptom.Should().Be("ทำความสะอาด");
        record.Cost.Should().Be(300m);
        record.ReportedBy.Should().Be(staff.Id);
        record.ResolvedAt.Should().NotBeNull();
        var stored = await StoredAsync(asset.Id);
        stored.NextMaintenanceDate.Should().Be(performed.AddMonths(6));
        stored.Status.Should().Be(AssetStatus.InUse);
    }

    [Fact]
    public async Task Keeps_the_date_the_job_was_done_not_the_date_it_was_typed_in()
    {
        var asset = await AssetWithIntervalAsync(6);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        var performed = Today.AddDays(-20);

        (await PreventiveAsync(client, asset.Id, performed)).StatusCode.Should().Be(HttpStatusCode.Created);

        var record = await factory.QueryAsync(db => db.MaintenanceRecords.AsNoTracking().Single());
        DateOnly.FromDateTime(record.ResolvedAt!.Value.ToOffset(TimeSpan.FromHours(7)).DateTime).Should().Be(performed);
        DateOnly.FromDateTime(record.ReportedAt.ToOffset(TimeSpan.FromHours(7)).DateTime).Should().Be(performed);
    }

    [Fact]
    public async Task An_older_job_entered_late_does_not_move_the_schedule_backwards()
    {
        var asset = await AssetWithIntervalAsync(6);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        var latest = Today.AddDays(-10);

        (await PreventiveAsync(client, asset.Id, latest)).StatusCode.Should().Be(HttpStatusCode.Created);
        (await PreventiveAsync(client, asset.Id, Today.AddDays(-400))).StatusCode.Should().Be(HttpStatusCode.Created);

        (await StoredAsync(asset.Id)).NextMaintenanceDate.Should().Be(latest.AddMonths(6));
        (await factory.QueryAsync(db => db.MaintenanceRecords.Count())).Should().Be(2);
    }

    [Fact]
    public async Task The_job_date_must_have_a_christian_year()
    {
        var asset = await AssetWithIntervalAsync(6);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var response = await PreventiveAsync(client, asset.Id, new DateOnly(1483, 1, 10));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors!["performedOn"].Should().Equal(Messages.ChristianYearRequired);
    }

    [Fact]
    public async Task A_category_without_an_interval_sets_no_next_date()
    {
        var asset = await AssetWithIntervalAsync(null, a => a.NextMaintenanceDate = new DateOnly(2031, 1, 1));
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        (await PreventiveAsync(client, asset.Id, Today)).StatusCode.Should().Be(HttpStatusCode.Created);

        (await StoredAsync(asset.Id)).NextMaintenanceDate.Should().Be(new DateOnly(2031, 1, 1));
    }

    [Fact]
    public async Task A_future_date_is_rejected()
    {
        var asset = await AssetWithIntervalAsync(6);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        (await PreventiveAsync(client, asset.Id, Today.AddDays(1))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await factory.QueryAsync(db => db.MaintenanceRecords.Count())).Should().Be(0);
    }

    [Fact]
    public async Task A_disposed_asset_is_refused_and_an_unknown_one_is_not_found()
    {
        var disposed = await AssetWithIntervalAsync(6, a => a.Status = AssetStatus.Disposed);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var response = await PreventiveAsync(client, disposed.Id, Today);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.AssetDisposedLocked);
        (await PreventiveAsync(client, Guid.NewGuid(), Today)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task General_users_cannot_record_it()
    {
        var asset = await AssetWithIntervalAsync(6);
        var client = await factory.CreateClientAsAsync(UserRole.User);

        (await PreventiveAsync(client, asset.Id, Today)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
