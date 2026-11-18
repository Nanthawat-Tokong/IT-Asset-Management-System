using System.Net;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;

namespace ItAsset.Api.Tests.Assets;

[Collection(ApiCollection.Name)]
public class AssetListTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Url = "/api/v1/assets";

    private HttpClient _staff = null!;

    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        _staff = await factory.CreateClientAsAsync(UserRole.Staff);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<PagedResult<AssetListItemDto>> ListAsync(string query = "")
    {
        var response = await _staff.GetAsync(Url + query);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.ReadJsonAsync<PagedResult<AssetListItemDto>>();
    }

    [Fact]
    public async Task Paginates_and_reports_total()
    {
        for (var i = 0; i < 25; i++)
        {
            await factory.Data.CreateAssetAsync();
        }

        var page = await ListAsync("?page=3&pageSize=10");

        page.Items.Should().HaveCount(5);
        page.Total.Should().Be(25);
        page.Page.Should().Be(3);
    }

    [Fact]
    public async Task Clamps_page_size()
    {
        (await ListAsync("?pageSize=10000")).PageSize.Should().Be(500);
    }

    [Theory]
    [InlineData("HP ProDesk")]
    [InlineData("prodesk hp")]
    [InlineData("  HP   G9 ")]
    public async Task Search_finds_words_spread_across_fields(string q)
    {
        await factory.Data.CreateAssetAsync();
        await factory.Data.CreateAssetAsync(a =>
        {
            a.Brand = "Lenovo";
            a.Model = "ThinkPad E14";
        });

        var page = await ListAsync("?q=" + Uri.EscapeDataString(q));

        page.Items.Should().ContainSingle().Which.Model.Should().Be("ProDesk 400 G9");
    }

    [Theory]
    [InlineData(11)]
    [InlineData(300)] // Without the limit this many words overflowed the stack and ended the whole API process.
    [InlineData(4000)]
    public async Task Search_with_too_many_words_returns_400(int words)
    {
        await factory.Data.CreateAssetAsync();

        var response = await _staff.GetAsync($"{Url}?q={string.Join('+', Enumerable.Repeat("hp", words))}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors!["q"].Should().Equal(AssetListQuery.SearchTooLong);
    }

    [Fact]
    public async Task Search_longer_than_the_limit_returns_400()
    {
        var response = await _staff.GetAsync($"{Url}?q={new string('a', AssetListQuery.MaxSearchLength + 1)}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors!["q"].Should().Equal(AssetListQuery.SearchTooLong);
    }

    [Fact]
    public async Task Search_at_the_limits_is_accepted()
    {
        await factory.Data.CreateAssetAsync();

        (await ListAsync("?q=" + string.Join('+', Enumerable.Repeat("hp", AssetListQuery.MaxSearchWords)))).Total.Should().Be(1);
        (await ListAsync("?q=" + new string('a', AssetListQuery.MaxSearchLength))).Total.Should().Be(0);
    }

    [Fact]
    public async Task Parallel_searches_at_the_word_limit_all_succeed()
    {
        await factory.Data.CreateAssetAsync();
        var q = string.Join('+', Enumerable.Repeat("hp", AssetListQuery.MaxSearchWords));

        var responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => _staff.GetAsync($"{Url}?q={q}")));

        responses.Should().OnlyContain(response => response.StatusCode == HttpStatusCode.OK);
    }

    [Fact]
    public async Task Search_requires_every_word_to_match()
    {
        await factory.Data.CreateAssetAsync();

        (await ListAsync("?q=" + Uri.EscapeDataString("HP ThinkPad"))).Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Search_trims_and_ignores_case()
    {
        await factory.Data.CreateAssetAsync(a => a.SerialNumber = "4CE509C1PX");
        await factory.Data.CreateAssetAsync(a => a.SerialNumber = "OTHER");

        var page = await ListAsync("?q=" + Uri.EscapeDataString("  4ce509 "));

        page.Items.Should().ContainSingle().Which.SerialNumber.Should().Be("4CE509C1PX");
    }

    [Theory]
    [InlineData("IT-000002")]
    [InlineData("7440-001-0002")]
    [InlineData("thinkpad")]
    [InlineData("lenovo")]
    public async Task Search_covers_code_gov_number_brand_and_model(string q)
    {
        await factory.Data.CreateAssetAsync();
        await factory.Data.CreateAssetAsync(a =>
        {
            a.GovAssetNo = "7440-001-0002/68";
            a.Brand = "Lenovo";
            a.Model = "ThinkPad E14";
        });

        (await ListAsync($"?q={q}")).Items.Should().ContainSingle().Which.AssetCode.Should().Be("IT-000002");
    }

    [Theory]
    [InlineData("_")]
    [InlineData("%25")]
    public async Task Search_treats_wildcards_literally(string q)
    {
        await factory.Data.CreateAssetAsync();

        (await ListAsync($"?q={q}")).Total.Should().Be(0);
    }

    [Fact]
    public async Task Combined_filters_apply_together()
    {
        var category = await factory.Data.CreateCategoryAsync("PC");
        var otherCategory = await factory.Data.CreateCategoryAsync("NB");
        var location = await factory.Data.CreateLocationAsync("L1");
        var otherLocation = await factory.Data.CreateLocationAsync("L2");
        var match = await factory.Data.CreateAssetAsync();
        await factory.Data.CreateAssetAsync(a => a.Status = AssetStatus.InUse);
        await factory.Data.CreateAssetAsync(a => a.CategoryId = otherCategory.Id);
        await factory.Data.CreateAssetAsync(a => a.LocationId = otherLocation.Id);

        var page = await ListAsync($"?status=SPARE&categoryId={category.Id}&locationId={location.Id}");

        page.Items.Should().ContainSingle().Which.Id.Should().Be(match.Id);
    }

    [Fact]
    public async Task Filters_by_department_and_holder()
    {
        var department = await factory.Data.CreateDepartmentAsync();
        var holder = await factory.CreateUserAsync(UserRole.User);
        var inDepartment = await factory.Data.CreateAssetAsync(a => a.DepartmentId = department.Id);
        var held = await factory.Data.CreateAssetAsync(a => a.HolderUserId = holder.Id);

        (await ListAsync($"?departmentId={department.Id}")).Items.Should().ContainSingle().Which.Id.Should().Be(inDepartment.Id);
        (await ListAsync($"?holderUserId={holder.Id}")).Items.Should().ContainSingle().Which.Id.Should().Be(held.Id);
    }

    [Fact]
    public async Task Warranty_before_filter()
    {
        var expiring = await factory.Data.CreateAssetAsync(a => a.WarrantyEnd = new DateOnly(2025, 6, 30));
        await factory.Data.CreateAssetAsync(a => a.WarrantyEnd = new DateOnly(2025, 7, 1));
        await factory.Data.CreateAssetAsync();

        var page = await ListAsync("?warrantyBefore=2025-06-30");

        page.Items.Should().ContainSingle().Which.Id.Should().Be(expiring.Id);
    }

    [Fact]
    public async Task Sort_by_warranty_end_descending()
    {
        await factory.Data.CreateAssetAsync(a => a.WarrantyEnd = new DateOnly(2025, 1, 1));
        await factory.Data.CreateAssetAsync(a => a.WarrantyEnd = new DateOnly(2027, 1, 1));
        await factory.Data.CreateAssetAsync();

        var page = await ListAsync("?sort=-warrantyEnd");

        page.Items.Select(a => a.WarrantyEnd).Should().Equal(new DateOnly(2027, 1, 1), new DateOnly(2025, 1, 1), null);
    }

    [Fact]
    public async Task Default_sort_is_newest_first_with_asset_code_as_tie_break()
    {
        await factory.Data.CreateAssetAsync();
        await factory.Data.CreateAssetAsync();
        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await factory.Data.CreateAssetAsync();

        (await ListAsync()).Items.Select(a => a.AssetCode).Should().Equal("IT-000003", "IT-000002", "IT-000001");
    }

    [Theory]
    [InlineData("?sort=foo", "sort")]
    [InlineData("?status=BROKEN", "status")]
    public async Task Invalid_sort_or_status_returns_400(string query, string field)
    {
        var response = await _staff.GetAsync(Url + query);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey(field);
    }

    [Fact]
    public async Task User_role_gets_403()
    {
        var user = await factory.CreateClientAsAsync(UserRole.User);

        (await user.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
