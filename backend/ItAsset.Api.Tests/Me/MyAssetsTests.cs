using System.Net;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;

namespace ItAsset.Api.Tests.Me;

[Collection(ApiCollection.Name)]
public class MyAssetsTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private Task<Asset> CreateHeldAsync(Guid holderId, AssetStatus status = AssetStatus.InUse) =>
        factory.Data.CreateAssetAsync(a =>
        {
            a.HolderUserId = holderId;
            a.Status = status;
        });

    [Fact]
    public async Task Returns_only_my_assets_excluding_disposed()
    {
        var me = await factory.CreateUserAsync(UserRole.User);
        var other = await factory.CreateUserAsync(UserRole.User);
        var mine = await CreateHeldAsync(me.Id);
        await CreateHeldAsync(me.Id, AssetStatus.Disposed);
        await CreateHeldAsync(other.Id);
        var client = await factory.CreateClientForAsync(me);

        var page = await (await client.GetAsync("/api/v1/me/assets")).ReadJsonAsync<PagedResult<AssetListItemDto>>();

        page.Total.Should().Be(1);
        page.Items.Should().ContainSingle().Which.Id.Should().Be(mine.Id);
    }

    [Fact]
    public async Task Requires_sign_in()
    {
        (await factory.CreateApiClient().GetAsync("/api/v1/me/assets")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
