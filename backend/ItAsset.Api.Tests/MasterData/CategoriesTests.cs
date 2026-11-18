using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.MasterData.Categories;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;

namespace ItAsset.Api.Tests.MasterData;

[Collection(ApiCollection.Name)]
public class CategoriesTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Url = "/api/v1/categories";

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static SaveCategoryRequest Valid(
        string? govCodePrefix = "7440-001",
        int usefulLifeYears = 3,
        int? maintenanceIntervalMonths = 6,
        CategoryKind kind = CategoryKind.Hardware) =>
        new("PC", "คอมพิวเตอร์", kind, govCodePrefix, usefulLifeYears, maintenanceIntervalMonths, true);

    private async Task<HttpResponseMessage> PostAsync(SaveCategoryRequest request)
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        return await staff.PostAsJsonAsync(Url, request, ApiJson.Options);
    }

    [Theory]
    [InlineData("kind")]
    [InlineData("isActive")]
    public async Task Create_category_with_missing_required_field_returns_400_and_creates_nothing(string missing)
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var body = new Dictionary<string, object?>
        {
            ["code"] = "PC",
            ["name"] = "คอมพิวเตอร์",
            ["kind"] = "HARDWARE",
            ["usefulLifeYears"] = 3,
            ["isActive"] = true,
        };
        body.Remove(missing);

        var response = await staff.PostAsJsonAsync(Url, body, ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await factory.QueryAsync(db => db.AssetCategories.Count())).Should().Be(0);
    }

    [Theory]
    [InlineData(0, 6, "usefulLifeYears")]
    [InlineData(51, 6, "usefulLifeYears")]
    [InlineData(3, 0, "maintenanceIntervalMonths")]
    [InlineData(3, 121, "maintenanceIntervalMonths")]
    public async Task Invalid_numbers_return_400(int years, int months, string field)
    {
        var response = await PostAsync(Valid(usefulLifeYears: years, maintenanceIntervalMonths: months));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey(field);
    }

    [Fact]
    public async Task Maintenance_interval_is_optional()
    {
        (await PostAsync(Valid(maintenanceIntervalMonths: null))).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Gov_prefix_format_is_validated()
    {
        (await PostAsync(Valid(govCodePrefix: "7440-001"))).StatusCode.Should().Be(HttpStatusCode.Created);

        var response = await PostAsync(Valid(govCodePrefix: "abc"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey("govCodePrefix");
    }

    [Fact]
    public async Task Kind_is_serialized_upper_snake()
    {
        var response = await PostAsync(Valid(kind: CategoryKind.Software));

        (await response.Content.ReadAsStringAsync()).Should().Contain("\"kind\":\"SOFTWARE\"");
    }

    [Fact]
    public async Task Update_and_delete_work_for_staff()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var category = await factory.Data.CreateCategoryAsync();

        var updated = await staff.PutAsJsonAsync($"{Url}/{category.Id}", Valid(usefulLifeYears: 5), ApiJson.Options);

        updated.StatusCode.Should().Be(HttpStatusCode.OK);
        (await updated.ReadJsonAsync<CategoryDto>()).UsefulLifeYears.Should().Be(5);
        (await staff.DeleteAsync($"{Url}/{category.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }
}
