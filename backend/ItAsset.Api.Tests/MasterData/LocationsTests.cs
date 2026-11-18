using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.MasterData.Locations;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;

namespace ItAsset.Api.Tests.MasterData;

[Collection(ApiCollection.Name)]
public class LocationsTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Url = "/api/v1/locations";

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Update_location_with_missing_required_active_flag_returns_400_and_keeps_it_active()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var location = await factory.Data.CreateLocationAsync();

        var response = await staff.PutAsJsonAsync($"{Url}/{location.Id}", new { code = "L1", name = "ชื่อใหม่" }, ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var stored = await factory.QueryAsync(db => db.Locations.Single(l => l.Id == location.Id));
        stored.IsActive.Should().BeTrue();
        stored.Name.Should().Be(location.Name);
    }

    [Fact]
    public async Task Crud_roundtrip_keeps_building_floor_room()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);

        var created = await staff.PostAsJsonAsync(Url, new SaveLocationRequest("B1-101", "ห้องเซิร์ฟเวอร์", "อาคาร 1", "1", " 101 ", true), ApiJson.Options);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var location = await created.ReadJsonAsync<LocationDto>();
        location.Building.Should().Be("อาคาร 1");
        location.Floor.Should().Be("1");
        location.Room.Should().Be("101");

        var updated = await staff.PutAsJsonAsync($"{Url}/{location.Id}", new SaveLocationRequest("B1-101", "ห้องเซิร์ฟเวอร์", "อาคาร 2", "  ", null, true), ApiJson.Options);
        updated.StatusCode.Should().Be(HttpStatusCode.OK);

        var stored = await (await staff.GetAsync($"{Url}/{location.Id}")).ReadJsonAsync<LocationDto>();
        stored.Building.Should().Be("อาคาร 2");
        stored.Floor.Should().BeNull();
        stored.Room.Should().BeNull();

        (await staff.DeleteAsync($"{Url}/{location.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task User_role_cannot_write()
    {
        var user = await factory.CreateClientAsAsync(UserRole.User);

        var response = await user.PostAsJsonAsync(Url, new SaveLocationRequest("L1", "ห้อง", null, null, null, true), ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Duplicate_code_returns_409()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        await factory.Data.CreateLocationAsync("L1");

        var response = await staff.PostAsJsonAsync(Url, new SaveLocationRequest("L1", "ห้อง", null, null, null, true), ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be("รหัส 'L1' มีอยู่แล้ว");
    }
}
