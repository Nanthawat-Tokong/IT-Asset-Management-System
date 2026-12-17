using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.StockCounts;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.StockCounts;

/// <summary>A scan that overlaps the close must leave the audit log saying exactly what was stored.</summary>
[Collection(ApiCollection.Name)]
public class StockCountRaceTests(ApiFactory factory) : IAsyncLifetime
{
    private RaceHost _host = null!;

    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        _host = new RaceHost(factory);
    }

    public async Task DisposeAsync() => await _host.DisposeAsync();

    private static bool UpdatesStockCountItems(string sql) =>
        sql.Contains("UPDATE stock_count_items", StringComparison.Ordinal);

    [Fact]
    public async Task A_scan_that_overlaps_the_close_is_audited_as_what_was_stored()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var session = await _host.LoginAsync(staff.Username);
        var client = _host.Client(session.AccessToken);
        var opened = await (await client.PostAsJsonAsync("/api/v1/stock-counts", new { name = "รอบ" }, ApiJson.Options)).ReadJsonAsync<StockCountDto>();

        var gate = _host.Sql.Arm(UpdatesStockCountItems);
        var close = client.PostAsync($"/api/v1/stock-counts/{opened.Id}/close", null);
        await gate.Reached;
        var scan = client.PostAsJsonAsync($"/api/v1/stock-counts/{opened.Id}/scans",
            new { text = asset.AssetCode, locationId = asset.LocationId }, ApiJson.Options);
        // Without a lock on the pending rows the scan finishes now, while the close is still paused.
        await Task.WhenAny(scan, Task.Delay(1500));
        gate.Open();
        await close;
        await scan;

        var item = await factory.QueryAsync(db => db.StockCountItems.AsNoTracking().Single());
        var audits = await factory.QueryAsync(db => db.AuditLogs.AsNoTracking()
            .Where(a => a.Action == ItAsset.Api.Infrastructure.Audit.AuditAction.Update && a.EntityType == nameof(StockCountItem) && a.EntityId == item.Id.ToString()).ToList());
        audits.Should().ContainSingle("one change was stored, so one audit entry exists");
        audits[0].After.Should().Contain(item.Result == StockCountResult.Missing ? "MISSING" : "FOUND");
    }
}
