using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.MasterData.Categories;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Assets;

/// <summary>A key is a secret: a token older than a deactivation or demotion must not reveal it.</summary>
[Collection(ApiCollection.Name)]
public class LicenseKeyStaleRightsTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<Guid> CreateKeyedAssetAsync()
    {
        var category = await factory.Data.CreateCategoryAsync("SW", CategoryKind.Software, null);
        var location = await factory.Data.CreateLocationAsync();
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var request = new CreateAssetRequest(
            category.Id, "Microsoft", "Office", null, null, null, null, null, null, null, null, null,
            "AAAAA-BBBBB-CCCCC-DDDDD", null, location.Id, null, null, AssetStatus.Spare, null, null, null);
        var response = await admin.PostAsJsonAsync("/api/v1/assets", request, ApiJson.Options);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!["id"]!.GetValue<Guid>();
    }

    [Fact]
    public async Task Deactivated_staff_with_a_live_token_cannot_reveal_the_key()
    {
        var id = await CreateKeyedAssetAsync();
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == staff.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false)));

        var response = await client.PostAsync($"/api/v1/assets/{id}/license-key/reveal", null);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.Forbidden);
    }

    [Fact]
    public async Task Demoted_staff_with_a_live_token_cannot_reveal_the_key()
    {
        var id = await CreateKeyedAssetAsync();
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == staff.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.User)));

        (await client.PostAsync($"/api/v1/assets/{id}/license-key/reveal", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
