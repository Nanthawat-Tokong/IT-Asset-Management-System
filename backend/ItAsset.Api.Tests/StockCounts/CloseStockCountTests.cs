using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.StockCounts;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.StockCounts;

[Collection(ApiCollection.Name)]
public class CloseStockCountTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<(HttpClient Client, Guid CountId)> OpenRoundAsync()
    {
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        var response = await client.PostAsJsonAsync("/api/v1/stock-counts", new { name = "รอบทดสอบ" }, ApiJson.Options);
        return (client, (await response.ReadJsonAsync<StockCountDto>()).Id);
    }

    private static Task<HttpResponseMessage> CloseAsync(HttpClient client, Guid id) =>
        client.PostAsync($"/api/v1/stock-counts/{id}/close", null);

    private static Task<HttpResponseMessage> DisposeAssetAsync(HttpClient client, Guid assetId) =>
        client.PostAsJsonAsync(
            $"/api/v1/assets/{assetId}/dispose",
            new { method = "DESTROY", reason = "ชำรุด", approvalDocNo = "พส 1/2569", disposedAt = "2026-11-01" },
            ApiJson.Options);

    [Fact]
    public async Task Closing_marks_every_pending_asset_missing_and_keeps_scanned_results()
    {
        var found = await factory.Data.CreateAssetAsync();
        var unseen = await factory.Data.CreateAssetAsync();
        var (client, countId) = await OpenRoundAsync();
        await client.PostAsJsonAsync($"/api/v1/stock-counts/{countId}/scans", new { text = found.AssetCode, locationId = found.LocationId }, ApiJson.Options);

        var response = await CloseAsync(client, countId);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var dto = await response.ReadJsonAsync<StockCountDto>();
        dto.Status.Should().Be(StockCountStatus.Closed);
        dto.Found.Should().Be(1);
        dto.Missing.Should().Be(1);
        dto.Pending.Should().Be(0);
        var items = await factory.QueryAsync(db => db.StockCountItems.AsNoTracking().ToList());
        items.Single(i => i.AssetId == unseen.Id).Result.Should().Be(StockCountResult.Missing);
        items.Single(i => i.AssetId == found.Id).Result.Should().Be(StockCountResult.Found);
        (await factory.QueryAsync(db => db.StockCounts.AsNoTracking().Single())).ClosedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task A_closed_round_cannot_be_closed_again_and_a_new_round_can_open()
    {
        await factory.Data.CreateAssetAsync();
        var (client, countId) = await OpenRoundAsync();
        (await CloseAsync(client, countId)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await CloseAsync(client, countId)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await client.PostAsJsonAsync("/api/v1/stock-counts", new { name = "รอบใหม่" }, ApiJson.Options))
            .StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Closing_checks_the_current_rights_and_the_round_exists()
    {
        var (client, countId) = await OpenRoundAsync();
        var user = await factory.CreateClientAsAsync(UserRole.User);
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var stale = await factory.CreateClientForAsync(staff);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == staff.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.User)));

        (await CloseAsync(user, countId)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CloseAsync(stale, countId)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CloseAsync(factory.CreateApiClient(), countId)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await CloseAsync(client, Guid.NewGuid())).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await factory.QueryAsync(db => db.StockCounts.AsNoTracking().Single())).Status.Should().Be(StockCountStatus.Open);
    }

    [Fact]
    public async Task Disposing_a_pending_asset_during_an_open_round_removes_it_from_the_round()
    {
        var gone = await factory.Data.CreateAssetAsync();
        var kept = await factory.Data.CreateAssetAsync();
        var (client, countId) = await OpenRoundAsync();

        (await DisposeAssetAsync(client, gone.Id)).StatusCode.Should().Be(HttpStatusCode.OK);

        var items = await factory.QueryAsync(db => db.StockCountItems.AsNoTracking().ToList());
        items.Select(i => i.AssetId).Should().BeEquivalentTo([kept.Id]);
        (await CloseAsync(client, countId)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.QueryAsync(db => db.StockCountItems.Count(i => i.Result == StockCountResult.Missing))).Should().Be(1);
    }

    [Fact]
    public async Task Disposing_an_asset_that_was_already_scanned_keeps_its_result()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var (client, countId) = await OpenRoundAsync();
        await client.PostAsJsonAsync($"/api/v1/stock-counts/{countId}/scans", new { text = asset.AssetCode, locationId = asset.LocationId }, ApiJson.Options);

        (await DisposeAssetAsync(client, asset.Id)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await factory.QueryAsync(db => db.StockCountItems.AsNoTracking().Single())).Result.Should().Be(StockCountResult.Found);
    }

    [Fact]
    public async Task Disposing_after_the_round_closed_leaves_the_closed_round_untouched()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var (client, countId) = await OpenRoundAsync();
        await CloseAsync(client, countId);

        (await DisposeAssetAsync(client, asset.Id)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await factory.QueryAsync(db => db.StockCountItems.AsNoTracking().Single())).Result.Should().Be(StockCountResult.Missing);
    }

    [Fact]
    public async Task Scans_closing_and_disposal_leave_audit_rows()
    {
        var scanned = await factory.Data.CreateAssetAsync();
        var unseen = await factory.Data.CreateAssetAsync();
        var disposed = await factory.Data.CreateAssetAsync();
        var (client, countId) = await OpenRoundAsync();
        await client.PostAsJsonAsync($"/api/v1/stock-counts/{countId}/scans", new { text = scanned.AssetCode, locationId = scanned.LocationId }, ApiJson.Options);
        (await DisposeAssetAsync(client, disposed.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await CloseAsync(client, countId)).StatusCode.Should().Be(HttpStatusCode.OK);

        var rows = await factory.QueryAsync(db => db.AuditLogs.AsNoTracking()
            .Where(a => a.EntityType == "StockCountItem" || a.EntityType == "StockCount").ToList());
        rows.Count(a => a.EntityType == "StockCountItem" && a.Action == ItAsset.Api.Infrastructure.Audit.AuditAction.Update).Should().Be(2); // scanned + unseen->missing
        rows.Count(a => a.EntityType == "StockCountItem" && a.Action == ItAsset.Api.Infrastructure.Audit.AuditAction.Delete).Should().Be(1);
        rows.Count(a => a.EntityType == "StockCount" && a.Action == ItAsset.Api.Infrastructure.Audit.AuditAction.Update).Should().Be(1);
        rows.Should().OnlyContain(a => a.UserId != null || a.Action == ItAsset.Api.Infrastructure.Audit.AuditAction.Create);
    }
}
