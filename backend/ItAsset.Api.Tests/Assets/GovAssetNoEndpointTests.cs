using System.Net;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;

namespace ItAsset.Api.Tests.Assets;

[Collection(ApiCollection.Name)]
public class GovAssetNoEndpointTests(ApiFactory factory) : IAsyncLifetime
{
    private HttpClient _staff = null!;

    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        _staff = await factory.CreateClientAsAsync(UserRole.Staff);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<string?> NextAsync(Guid categoryId, string? purchaseDate = null)
    {
        var query = purchaseDate is null ? "" : $"&purchaseDate={purchaseDate}";
        var response = await _staff.GetAsync($"/api/v1/assets/gov-asset-no/next?categoryId={categoryId}{query}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.ReadJsonAsync<GovAssetNoProposal>()).Proposal;
    }

    [Fact]
    public async Task Buddhist_year_purchase_date_is_refused_instead_of_giving_a_wrong_fiscal_year()
    {
        var category = await factory.Data.CreateCategoryAsync();

        var response = await _staff.GetAsync($"/api/v1/assets/gov-asset-no/next?categoryId={category.Id}&purchaseDate=2568-04-01");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors!["purchaseDate"].Should().Equal(Messages.ChristianYearRequired);
    }

    [Fact]
    public async Task Next_is_max_plus_one_within_prefix_and_fiscal_year()
    {
        var category = await factory.Data.CreateCategoryAsync();
        await factory.Data.CreateAssetAsync(a => a.GovAssetNo = "7440-001-0001/68");
        await factory.Data.CreateAssetAsync(a => a.GovAssetNo = "7440-001-0003/68");
        await factory.Data.CreateAssetAsync(a => a.GovAssetNo = "7440-001-0009/69");
        await factory.Data.CreateAssetAsync(a => a.GovAssetNo = "7440-002-0050/68");

        (await NextAsync(category.Id, "2025-05-01")).Should().Be("7440-001-0004/68");
    }

    [Fact]
    public async Task Fiscal_year_boundary_changes_suffix()
    {
        var category = await factory.Data.CreateCategoryAsync();

        (await NextAsync(category.Id, "2025-09-30")).Should().Be("7440-001-0001/68");
        (await NextAsync(category.Id, "2025-10-01")).Should().Be("7440-001-0001/69");
    }

    [Fact]
    public async Task Uses_today_in_thailand_when_no_purchase_date_is_given()
    {
        var category = await factory.Data.CreateCategoryAsync();
        factory.Clock.Now = new DateTimeOffset(2025, 9, 30, 17, 30, 0, TimeSpan.Zero); // 00:30 on 1 Oct in Thailand
        _staff = await factory.CreateClientAsAsync(UserRole.Staff); // The earlier token is not valid yet at this time.

        (await NextAsync(category.Id)).Should().Be("7440-001-0001/69");
    }

    [Fact]
    public async Task Null_when_category_has_no_prefix()
    {
        var category = await factory.Data.CreateCategoryAsync(govCodePrefix: null);

        (await NextAsync(category.Id, "2025-05-01")).Should().BeNull();
    }

    [Fact]
    public async Task Unknown_category_returns_404()
    {
        var response = await _staff.GetAsync($"/api/v1/assets/gov-asset-no/next?categoryId={Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
