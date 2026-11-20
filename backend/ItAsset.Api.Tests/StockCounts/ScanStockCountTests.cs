using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.MasterData.Locations;
using ItAsset.Api.Modules.StockCounts;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.StockCounts;

[Collection(ApiCollection.Name)]
public class ScanStockCountTests(ApiFactory factory) : IAsyncLifetime
{
    private Location _room1 = null!;
    private Location _room2 = null!;

    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        _room1 = await factory.Data.CreateLocationAsync("R1");
        _room2 = await factory.Data.CreateLocationAsync("R2");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<(HttpClient Client, Guid CountId)> OpenRoundAsync()
    {
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        var response = await client.PostAsJsonAsync("/api/v1/stock-counts", new { name = "รอบทดสอบ" }, ApiJson.Options);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (client, (await response.ReadJsonAsync<StockCountDto>()).Id);
    }

    private static Task<HttpResponseMessage> ScanAsync(HttpClient client, Guid countId, string text, Guid locationId) =>
        client.PostAsJsonAsync($"/api/v1/stock-counts/{countId}/scans", new { text, locationId }, ApiJson.Options);

    private Task<StockCountItem> ItemAsync(Guid countId, Guid assetId) =>
        factory.QueryAsync(db => db.StockCountItems.AsNoTracking().Single(i => i.StockCountId == countId && i.AssetId == assetId));

    /// <summary>A scan made offline and sent later keeps the time it was made, within the round's own time.</summary>
    [Theory]
    [InlineData(-30, -30)]
    [InlineData(+30, 0)]
    [InlineData(-24 * 60, null)]
    public async Task A_scan_sent_later_keeps_the_time_it_was_made(int minutesFromNow, int? expectedMinutesFromNow)
    {
        var asset = await factory.Data.CreateAssetAsync(a => a.LocationId = _room1.Id);
        factory.Clock.Now = factory.Clock.Now.AddHours(-1);
        var (_, countId) = await OpenRoundAsync();
        var opened = factory.Clock.Now;
        factory.Clock.Now = factory.Clock.Now.AddHours(1);
        var now = factory.Clock.Now;
        // A fresh sign-in: the first one's access token has expired during the hour.
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var response = await client.PostAsJsonAsync($"/api/v1/stock-counts/{countId}/scans",
            new { text = asset.AssetCode, locationId = _room1.Id, scannedAt = now.AddMinutes(minutesFromNow) }, ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        // In the future: now. Before the round opened: the opening time.
        var expected = expectedMinutesFromNow is { } m ? now.AddMinutes(m) : opened;
        (await ItemAsync(countId, asset.Id)).ScannedAt.Should().BeCloseTo(expected, TimeSpan.FromSeconds(1));
    }

    [Theory]
    [InlineData("code")]
    [InlineData("url")]
    public async Task Scanning_the_system_label_marks_the_asset_found_in_its_place(string form)
    {
        var asset = await factory.Data.CreateAssetAsync(a => a.LocationId = _room1.Id);
        var (client, countId) = await OpenRoundAsync();
        var text = form == "code" ? asset.AssetCode : $"https://assets.example.org/a/{asset.AssetCode}";

        var response = await ScanAsync(client, countId, text, _room1.Id);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.ReadJsonAsync<ScanResultDto>();
        result.Outcome.Should().Be(ScanOutcome.Found);
        result.AssetCode.Should().Be(asset.AssetCode);
        var item = await ItemAsync(countId, asset.Id);
        item.Result.Should().Be(StockCountResult.Found);
        item.FoundLocationId.Should().Be(_room1.Id);
        item.ScannedBy.Should().NotBeNull();
        item.ScannedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Scanning_in_another_place_marks_it_misplaced_without_moving_the_asset()
    {
        var asset = await factory.Data.CreateAssetAsync(a => a.LocationId = _room1.Id);
        var (client, countId) = await OpenRoundAsync();

        var result = await (await ScanAsync(client, countId, asset.AssetCode, _room2.Id)).ReadJsonAsync<ScanResultDto>();

        result.Outcome.Should().Be(ScanOutcome.Misplaced);
        (await ItemAsync(countId, asset.Id)).FoundLocationId.Should().Be(_room2.Id);
        (await factory.QueryAsync(db => db.Assets.AsNoTracking().Single(a => a.Id == asset.Id))).LocationId.Should().Be(_room1.Id);
    }

    [Fact]
    public async Task A_vendor_label_is_matched_by_its_serial_number()
    {
        var asset = await factory.Data.CreateAssetAsync(a => a.SerialNumber = "SN123456");
        var (client, countId) = await OpenRoundAsync();

        var result = await (await ScanAsync(client, countId, "Serial Number: sn123456\nModel: ProDesk", asset.LocationId)).ReadJsonAsync<ScanResultDto>();

        result.Outcome.Should().Be(ScanOutcome.Found);
        result.AssetCode.Should().Be(asset.AssetCode);
    }

    [Fact]
    public async Task An_unparsable_label_is_matched_by_the_stored_raw_text()
    {
        var asset = await factory.Data.CreateAssetAsync(a => a.QrRaw = "VENDOR-STICKER-XYZ-0001");
        var (client, countId) = await OpenRoundAsync();

        var result = await (await ScanAsync(client, countId, "VENDOR-STICKER-XYZ-0001", asset.LocationId)).ReadJsonAsync<ScanResultDto>();

        result.Outcome.Should().Be(ScanOutcome.Found);
        result.AssetCode.Should().Be(asset.AssetCode);
    }

    [Fact]
    public async Task Scanning_twice_reports_already_scanned_and_keeps_the_first_result()
    {
        var asset = await factory.Data.CreateAssetAsync(a => a.LocationId = _room1.Id);
        var (client, countId) = await OpenRoundAsync();
        await ScanAsync(client, countId, asset.AssetCode, _room1.Id);

        var second = await (await ScanAsync(client, countId, asset.AssetCode, _room2.Id)).ReadJsonAsync<ScanResultDto>();

        second.Outcome.Should().Be(ScanOutcome.AlreadyScanned);
        var item = await ItemAsync(countId, asset.Id);
        item.Result.Should().Be(StockCountResult.Found);
        item.FoundLocationId.Should().Be(_room1.Id);
    }

    [Fact]
    public async Task Unknown_text_is_not_an_error_and_comes_back_for_manual_lookup()
    {
        await factory.Data.CreateAssetAsync();
        var (client, countId) = await OpenRoundAsync();

        var response = await ScanAsync(client, countId, "SOMETHING-UNKNOWN-999", _room1.Id);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.ReadJsonAsync<ScanResultDto>();
        result.Outcome.Should().Be(ScanOutcome.NotFound);
        result.RawText.Should().Be("SOMETHING-UNKNOWN-999");
        result.AssetId.Should().BeNull();
    }

    [Fact]
    public async Task An_asset_created_after_the_round_opened_is_reported_as_not_in_the_count()
    {
        var (client, countId) = await OpenRoundAsync();
        var late = await factory.Data.CreateAssetAsync();

        var result = await (await ScanAsync(client, countId, late.AssetCode, _room1.Id)).ReadJsonAsync<ScanResultDto>();

        result.Outcome.Should().Be(ScanOutcome.NotInCount);
        result.AssetCode.Should().Be(late.AssetCode);
        (await factory.QueryAsync(db => db.StockCountItems.Count())).Should().Be(0);
    }

    [Fact]
    public async Task A_license_key_in_the_scanned_text_is_masked_before_it_is_stored_or_returned()
    {
        const string key = "ABCDE-12345-FGHIJ-67890-KLMNO";
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.SerialNumber = "SNKEY1";
            a.LicenseKey = key;
        });
        var (client, countId) = await OpenRoundAsync();

        // Unlabelled, so only the asset's own known key can mask it; the item must really be stored.
        var response = await ScanAsync(client, countId, $"Serial Number: SNKEY1\nOffice {key}", asset.LocationId);

        var result = await response.ReadJsonAsync<ScanResultDto>();
        result.Outcome.Should().Be(ScanOutcome.Found);
        result.RawText.Should().NotContain(key);
        var item = await ItemAsync(countId, asset.Id);
        item.Result.Should().Be(StockCountResult.Found);
        item.RawScan.Should().NotBeNullOrEmpty().And.NotContain(key);
    }

    [Fact]
    public async Task A_key_set_after_the_scan_is_masked_in_the_stored_raw_scan()
    {
        var asset = await factory.Data.CreateAssetAsync(a => a.SerialNumber = "SNP1");
        var (client, countId) = await OpenRoundAsync();
        const string key = "ZZZZZ-12345-FGHIJ-67890-KLMNO";
        await ScanAsync(client, countId, $"Serial Number: SNP1\nOffice {key}", asset.LocationId);
        (await ItemAsync(countId, asset.Id)).RawScan.Should().Contain(key);

        var put = await client.PutAsJsonAsync($"/api/v1/assets/{asset.Id}/license-key",
            new { licenseKey = key, rowVersion = asset.RowVersion }, ApiJson.Options);

        put.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ItemAsync(countId, asset.Id)).RawScan.Should().NotContain(key);
    }

    [Fact]
    public async Task Scanning_into_a_closed_round_is_a_conflict()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var (client, countId) = await OpenRoundAsync();
        await factory.ExecuteAsync(async db =>
            await db.StockCounts.Where(s => s.Id == countId).ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, StockCountStatus.Closed)));

        (await ScanAsync(client, countId, asset.AssetCode, asset.LocationId)).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Invalid_input_is_rejected()
    {
        var (client, countId) = await OpenRoundAsync();

        (await ScanAsync(client, countId, "", _room1.Id)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ScanAsync(client, countId, "x", Guid.Empty)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ScanAsync(client, countId, "x", Guid.NewGuid())).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ScanAsync(client, Guid.NewGuid(), "x", _room1.Id)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Items_can_be_listed_and_filtered_by_result()
    {
        var a = await factory.Data.CreateAssetAsync(x => x.LocationId = _room1.Id);
        await factory.Data.CreateAssetAsync(x => x.LocationId = _room1.Id);
        var (client, countId) = await OpenRoundAsync();
        await ScanAsync(client, countId, a.AssetCode, _room1.Id);

        var all = await client.GetFromJsonAsync<PagedResult<StockCountItemDto>>($"/api/v1/stock-counts/{countId}/items", ApiJson.Options);
        var found = await client.GetFromJsonAsync<PagedResult<StockCountItemDto>>($"/api/v1/stock-counts/{countId}/items?result=FOUND", ApiJson.Options);
        var bad = await client.GetAsync($"/api/v1/stock-counts/{countId}/items?result=NOPE");

        all!.Total.Should().Be(2);
        found!.Items.Should().ContainSingle().Which.AssetCode.Should().Be(a.AssetCode);
        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Users_and_demoted_staff_cannot_scan_or_list_items()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var (_, countId) = await OpenRoundAsync();
        var user = await factory.CreateClientAsAsync(UserRole.User);
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var staleClient = await factory.CreateClientForAsync(staff);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == staff.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.User)));

        (await ScanAsync(user, countId, asset.AssetCode, _room1.Id)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ScanAsync(staleClient, countId, asset.AssetCode, _room1.Id)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await user.GetAsync($"/api/v1/stock-counts/{countId}/items")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await staleClient.GetAsync($"/api/v1/stock-counts/{countId}/items")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await factory.QueryAsync(db => db.StockCountItems.Count(i => i.Result != StockCountResult.Pending))).Should().Be(0);
    }

    [Fact]
    public async Task The_matched_assets_own_license_key_is_masked_even_without_a_label()
    {
        const string key = "ZZTOP-98765-ABCDE";
        var asset = await factory.Data.CreateAssetAsync(a => { a.SerialNumber = "SN-KEY-1"; a.LicenseKey = key; });
        var (client, countId) = await OpenRoundAsync();

        var response = await ScanAsync(client, countId, $"Serial Number: SN-KEY-1\nSomething {key}", asset.LocationId);

        var result = await response.ReadJsonAsync<ScanResultDto>();
        result.Outcome.Should().Be(ScanOutcome.Found);
        result.RawText.Should().NotContain(key);
        (await ItemAsync(countId, asset.Id)).RawScan.Should().NotBeNull().And.NotContain(key);
    }
}
