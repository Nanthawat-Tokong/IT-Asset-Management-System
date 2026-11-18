using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.StockCounts;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.StockCounts;

[Collection(ApiCollection.Name)]
public class OpenStockCountTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static Task<HttpResponseMessage> OpenAsync(HttpClient client, string name = "ตรวจนับประจำปี 2569") =>
        client.PostAsJsonAsync("/api/v1/stock-counts", new { name }, ApiJson.Options);

    [Fact]
    public async Task Opening_snapshots_every_asset_that_is_not_disposed_as_pending()
    {
        var kept = await factory.Data.CreateAssetAsync();
        var inUse = await factory.Data.CreateAssetAsync(a => a.Status = AssetStatus.InUse);
        await factory.Data.CreateAssetAsync(a => a.Status = AssetStatus.Disposed);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var response = await OpenAsync(client);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var items = await factory.QueryAsync(db => db.StockCountItems.AsNoTracking().ToList());
        items.Select(i => i.AssetId).Should().BeEquivalentTo([kept.Id, inUse.Id]);
        items.Should().OnlyContain(i => i.Result == StockCountResult.Pending && i.ExpectedLocationId == kept.LocationId);
        var count = await factory.QueryAsync(db => db.StockCounts.AsNoTracking().Single());
        count.Status.Should().Be(StockCountStatus.Open);
        count.Name.Should().Be("ตรวจนับประจำปี 2569");
    }

    [Fact]
    public async Task Opening_waits_for_a_disposal_in_flight_and_leaves_the_disposed_asset_out()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        await using var connection = new Npgsql.NpgsqlConnection(factory.ConnectionString);
        await connection.OpenAsync();
        await using var disposal = await connection.BeginTransactionAsync();
        await new Npgsql.NpgsqlCommand($"SELECT 1 FROM assets WHERE id = '{asset.Id}' FOR NO KEY UPDATE", connection, disposal).ExecuteNonQueryAsync();
        await new Npgsql.NpgsqlCommand($"UPDATE assets SET status = 'DISPOSED' WHERE id = '{asset.Id}'", connection, disposal).ExecuteNonQueryAsync();

        var opening = OpenAsync(client);
        await Task.Delay(1500);
        opening.IsCompleted.Should().BeFalse("opening must wait for the disposal that is still in flight");
        await disposal.CommitAsync();

        (await opening).StatusCode.Should().Be(HttpStatusCode.Created);
        (await factory.QueryAsync(db => db.StockCountItems.Count())).Should().Be(0);
    }

    [Fact]
    public async Task Opening_a_second_round_while_one_is_open_is_a_conflict()
    {
        await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        (await OpenAsync(client)).StatusCode.Should().Be(HttpStatusCode.Created);

        var second = await OpenAsync(client, "รอบสอง");

        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await factory.QueryAsync(db => db.StockCounts.Count())).Should().Be(1);
    }

    [Fact]
    public async Task Two_simultaneous_openings_create_exactly_one_round()
    {
        await factory.Data.CreateAssetAsync();
        var clientA = await factory.CreateClientAsAsync(UserRole.Staff);
        var clientB = await factory.CreateClientAsAsync(UserRole.Admin);

        var responses = await Task.WhenAll(OpenAsync(clientA, "A"), OpenAsync(clientB, "B"));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).Should().Be(1);
        (await factory.QueryAsync(db => db.StockCounts.Count())).Should().Be(1);
    }

    [Fact]
    public async Task Detail_and_list_show_the_summary_counts()
    {
        await factory.Data.CreateAssetAsync();
        await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        var created = await (await OpenAsync(client)).ReadJsonAsync<StockCountDto>();

        var detail = await client.GetFromJsonAsync<StockCountDto>($"/api/v1/stock-counts/{created.Id}", ApiJson.Options);
        var list = await client.GetFromJsonAsync<PagedResult<StockCountDto>>("/api/v1/stock-counts", ApiJson.Options);

        detail!.Total.Should().Be(2);
        detail.Pending.Should().Be(2);
        detail.Found.Should().Be(0);
        detail.Status.Should().Be(StockCountStatus.Open);
        list!.Items.Should().ContainSingle().Which.Id.Should().Be(created.Id);
    }

    [Fact]
    public async Task Missing_round_is_not_found()
    {
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        (await client.GetAsync($"/api/v1/stock-counts/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Name_is_required()
    {
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        (await OpenAsync(client, "  ")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Users_and_anonymous_callers_are_refused()
    {
        var user = await factory.CreateClientAsAsync(UserRole.User);

        (await OpenAsync(user)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await user.GetAsync("/api/v1/stock-counts")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await OpenAsync(factory.CreateApiClient())).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Staff_demoted_after_sign_in_cannot_open_a_round()
    {
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == staff.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.User)));

        (await OpenAsync(client)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await factory.QueryAsync(db => db.StockCounts.Count())).Should().Be(0);
    }
}
