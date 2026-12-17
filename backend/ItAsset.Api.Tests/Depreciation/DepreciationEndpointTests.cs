using System.Net;
using ItAsset.Api.Modules.Depreciation;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;

namespace ItAsset.Api.Tests.Depreciation;

[Collection(ApiCollection.Name)]
public class DepreciationEndpointTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Book_value_today_accrues_the_running_fiscal_year_by_days()
    {
        factory.Clock.Now = new DateTimeOffset(2026, 12, 31, 5, 0, 0, TimeSpan.Zero);
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.PurchaseDate = new DateOnly(2025, 10, 1);
            a.PurchasePrice = 30001m;
        });
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var response = await client.GetAsync($"/api/v1/assets/{asset.Id}/depreciation");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var dto = await response.ReadJsonAsync<DepreciationDto>();
        dto.AsOf.Should().Be(new DateOnly(2026, 12, 31));
        // FY2026 in full (10,000) + 92 of 365 days of FY2027 (2,520.55)
        dto.AccumulatedDepreciation.Should().Be(12520.55m);
        dto.BookValue.Should().Be(17480.45m);
        dto.Schedule.Should().HaveCount(3);
    }

    [Fact]
    public async Task An_asset_without_a_price_or_date_has_no_depreciation()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var dto = await (await client.GetAsync($"/api/v1/assets/{asset.Id}/depreciation")).ReadJsonAsync<DepreciationDto>();

        dto.AccumulatedDepreciation.Should().Be(0m);
        dto.BookValue.Should().BeNull();
        dto.Schedule.Should().BeEmpty();
    }

    [Fact]
    public async Task A_fully_depreciated_asset_stays_at_one_baht()
    {
        factory.Clock.Now = new DateTimeOffset(2035, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.PurchaseDate = new DateOnly(2025, 10, 1);
            a.PurchasePrice = 30001m;
        });
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var dto = await (await client.GetAsync($"/api/v1/assets/{asset.Id}/depreciation")).ReadJsonAsync<DepreciationDto>();

        dto.BookValue.Should().Be(1m);
    }

    [Fact]
    public async Task Unknown_asset_is_404_and_a_plain_user_is_403()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var user = await factory.CreateClientAsAsync(UserRole.User);

        (await staff.GetAsync($"/api/v1/assets/{Guid.NewGuid()}/depreciation")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await user.GetAsync($"/api/v1/assets/{asset.Id}/depreciation")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await factory.CreateApiClient().GetAsync($"/api/v1/assets/{asset.Id}/depreciation")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
