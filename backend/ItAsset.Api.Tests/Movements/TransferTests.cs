using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Movements;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Movements;

[Collection(ApiCollection.Name)]
public class TransferTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static Task<HttpResponseMessage> TransferAsync(
        HttpClient client, Guid assetId, Guid? location = null, Guid? department = null, Guid? holder = null, string? note = null) =>
        client.PostAsJsonAsync(
            $"/api/v1/assets/{assetId}/transfer",
            new { toLocationId = location, toDepartmentId = department, toHolderId = holder, note },
            ApiJson.Options);

    private Task<Asset> StoredAsync(Guid id) => factory.QueryAsync(db => db.Assets.AsNoTracking().Single(a => a.Id == id));

    private Task<List<AssetMovement>> MovementsOfAsync(Guid id) =>
        factory.QueryAsync(db => db.AssetMovements.AsNoTracking().Where(m => m.AssetId == id).ToList());

    [Fact]
    public async Task Transfer_changes_place_department_and_holder_and_keeps_the_status()
    {
        var oldHolder = await factory.CreateUserAsync(UserRole.User);
        var newHolder = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.Status = AssetStatus.InUse;
            a.HolderUserId = oldHolder.Id;
        });
        var newLocation = await factory.Data.CreateLocationAsync("L2");
        var newDepartment = await factory.Data.CreateDepartmentAsync();
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);

        var response = await TransferAsync(client, asset.Id, newLocation.Id, newDepartment.Id, newHolder.Id, "ย้ายห้อง");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var stored = await StoredAsync(asset.Id);
        stored.Status.Should().Be(AssetStatus.InUse);
        stored.LocationId.Should().Be(newLocation.Id);
        stored.DepartmentId.Should().Be(newDepartment.Id);
        stored.HolderUserId.Should().Be(newHolder.Id);
        var movement = (await MovementsOfAsync(asset.Id)).Should().ContainSingle().Subject;
        movement.Type.Should().Be(MovementType.Transfer);
        movement.FromLocationId.Should().Be(asset.LocationId);
        movement.ToLocationId.Should().Be(newLocation.Id);
        movement.FromDepartmentId.Should().BeNull();
        movement.ToDepartmentId.Should().Be(newDepartment.Id);
        movement.FromHolderId.Should().Be(oldHolder.Id);
        movement.ToHolderId.Should().Be(newHolder.Id);
        movement.PerformedBy.Should().Be(staff.Id);
    }

    [Fact]
    public async Task Transfer_of_only_the_place_leaves_the_holder_and_department()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var department = await factory.Data.CreateDepartmentAsync();
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.Status = AssetStatus.InUse;
            a.HolderUserId = holder.Id;
            a.DepartmentId = department.Id;
        });
        var newLocation = await factory.Data.CreateLocationAsync("L2");
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        (await TransferAsync(client, asset.Id, newLocation.Id)).StatusCode.Should().Be(HttpStatusCode.OK);

        var stored = await StoredAsync(asset.Id);
        stored.LocationId.Should().Be(newLocation.Id);
        stored.HolderUserId.Should().Be(holder.Id);
        stored.DepartmentId.Should().Be(department.Id);
    }

    [Fact]
    public async Task Transfer_that_changes_nothing_is_rejected()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var empty = await TransferAsync(client, asset.Id);
        var same = await TransferAsync(client, asset.Id, location: asset.LocationId);

        foreach (var response in new[] { empty, same })
        {
            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await response.ReadProblemAsync()).Detail.Should().Be(Messages.NothingChanged);
        }

        (await MovementsOfAsync(asset.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task Transfer_rejects_unusable_targets()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var inactiveLocation = await factory.Data.CreateLocationAsync("L9", isActive: false);
        var inactiveDepartment = await factory.Data.CreateDepartmentAsync("D9", isActive: false);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        (await TransferAsync(client, asset.Id, location: inactiveLocation.Id)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await TransferAsync(client, asset.Id, department: inactiveDepartment.Id)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await TransferAsync(client, asset.Id, location: Guid.NewGuid())).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await TransferAsync(client, asset.Id, holder: Guid.NewGuid())).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_spare_asset_cannot_be_given_a_holder_by_transfer()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var response = await TransferAsync(client, asset.Id, holder: holder.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.InvalidAssetState);
    }

    [Theory]
    [InlineData(AssetStatus.Repair, Messages.InvalidAssetState)]
    [InlineData(AssetStatus.Disposed, Messages.AssetDisposedLocked)]
    public async Task Transfer_is_refused_while_in_repair_or_disposed(AssetStatus status, string detail)
    {
        var asset = await factory.Data.CreateAssetAsync(a => a.Status = status);
        var location = await factory.Data.CreateLocationAsync("L2");
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var response = await TransferAsync(client, asset.Id, location.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be(detail);
    }

    [Fact]
    public async Task General_users_cannot_transfer_or_read_movements()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var location = await factory.Data.CreateLocationAsync("L2");
        var client = await factory.CreateClientAsAsync(UserRole.User);

        (await TransferAsync(client, asset.Id, location.Id)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await client.GetAsync($"/api/v1/assets/{asset.Id}/movements")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Movement_history_lists_newest_first_with_names_and_pages()
    {
        var holder = await factory.CreateUserAsync(UserRole.User, fullName: "สมชาย ใจดี");
        var asset = await factory.Data.CreateAssetAsync();
        var staff = await factory.CreateUserAsync(UserRole.Staff, fullName: "เจ้าหน้าที่ หนึ่ง");
        var client = await factory.CreateClientForAsync(staff);
        (await client.PostAsJsonAsync($"/api/v1/assets/{asset.Id}/assign", new { holderId = holder.Id }, ApiJson.Options)).EnsureSuccessStatusCode();
        factory.Clock.Advance(TimeSpan.FromMinutes(5));
        (await client.PostAsJsonAsync($"/api/v1/assets/{asset.Id}/unassign", new { note = "คืน" }, ApiJson.Options)).EnsureSuccessStatusCode();

        var page = await (await client.GetAsync($"/api/v1/assets/{asset.Id}/movements?pageSize=1")).ReadJsonAsync<PagedResult<MovementDto>>();

        page.Total.Should().Be(2);
        var latest = page.Items.Should().ContainSingle().Subject;
        latest.Type.Should().Be(MovementType.Unassign);
        latest.FromHolderName.Should().Be("สมชาย ใจดี");
        latest.PerformedByName.Should().Be("เจ้าหน้าที่ หนึ่ง");
        latest.Note.Should().Be("คืน");
    }

    [Fact]
    public async Task Movement_history_of_an_unknown_asset_is_not_found()
    {
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        (await client.GetAsync($"/api/v1/assets/{Guid.NewGuid()}/movements")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
