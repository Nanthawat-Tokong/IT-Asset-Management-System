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
public class AssignUnassignTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static Task<HttpResponseMessage> AssignAsync(HttpClient client, Guid assetId, Guid? holderId, string? note = null) =>
        client.PostAsJsonAsync($"/api/v1/assets/{assetId}/assign", new { holderId, note }, ApiJson.Options);

    private static Task<HttpResponseMessage> UnassignAsync(HttpClient client, Guid assetId, string? note = null) =>
        client.PostAsJsonAsync($"/api/v1/assets/{assetId}/unassign", new { note }, ApiJson.Options);

    private Task<List<AssetMovement>> MovementsOfAsync(Guid assetId) =>
        factory.QueryAsync(db => db.AssetMovements.AsNoTracking().Where(m => m.AssetId == assetId).ToList());

    private Task<Asset> StoredAsync(Guid id) => factory.QueryAsync(db => db.Assets.AsNoTracking().Single(a => a.Id == id));

    private static async Task ShouldBeConflictAsync(HttpResponseMessage response, string detail)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be(detail);
    }

    [Fact]
    public async Task Assign_moves_a_spare_asset_to_in_use_with_a_holder_and_a_movement()
    {
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var holder = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientForAsync(staff);

        var response = await AssignAsync(client, asset.Id, holder.Id, "มอบให้ใช้งาน");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var detail = await response.ReadJsonAsync<AssetDetailDto>();
        detail.Status.Should().Be(AssetStatus.InUse);
        detail.HolderUserId.Should().Be(holder.Id);
        var movement = (await MovementsOfAsync(asset.Id)).Should().ContainSingle().Subject;
        movement.Type.Should().Be(MovementType.Assign);
        movement.FromHolderId.Should().BeNull();
        movement.ToHolderId.Should().Be(holder.Id);
        movement.PerformedBy.Should().Be(staff.Id);
        movement.Note.Should().Be("มอบให้ใช้งาน");
    }

    [Theory]
    [InlineData(AssetStatus.InUse)]
    [InlineData(AssetStatus.Repair)]
    public async Task Assign_rejects_an_asset_that_is_not_spare(AssetStatus status)
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync(a => a.Status = status);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        await ShouldBeConflictAsync(await AssignAsync(client, asset.Id, holder.Id), Messages.InvalidAssetState);

        (await MovementsOfAsync(asset.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task Assign_rejects_a_disposed_asset()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync(a => a.Status = AssetStatus.Disposed);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        await ShouldBeConflictAsync(await AssignAsync(client, asset.Id, holder.Id), Messages.AssetDisposedLocked);
    }

    [Fact]
    public async Task Assign_rejects_a_missing_or_inactive_holder()
    {
        var inactive = await factory.CreateUserAsync(UserRole.User, isActive: false);
        var asset = await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var none = await AssignAsync(client, asset.Id, null);
        none.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await none.ReadProblemAsync()).Errors!["holderId"].Should().Contain(Messages.HolderRequired);

        // Same message as bulk assign: the holder was chosen but is closed or gone.
        foreach (var holderId in new[] { inactive.Id, Guid.NewGuid() })
        {
            var response = await AssignAsync(client, asset.Id, holderId);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await response.ReadProblemAsync()).Errors!["holderId"].Should().Contain(Messages.TargetNotFound);
        }

        (await StoredAsync(asset.Id)).Status.Should().Be(AssetStatus.Spare);
    }

    [Fact]
    public async Task Assign_of_an_unknown_asset_is_not_found()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        (await AssignAsync(client, Guid.NewGuid(), holder.Id)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Unassign_returns_an_in_use_asset_to_spare_and_clears_the_holder()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.Status = AssetStatus.InUse;
            a.HolderUserId = holder.Id;
        });
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);

        var response = await UnassignAsync(client, asset.Id, "คืนเข้าคลัง");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var stored = await StoredAsync(asset.Id);
        stored.Status.Should().Be(AssetStatus.Spare);
        stored.HolderUserId.Should().BeNull();
        var movement = (await MovementsOfAsync(asset.Id)).Should().ContainSingle().Subject;
        movement.Type.Should().Be(MovementType.Unassign);
        movement.FromHolderId.Should().Be(holder.Id);
        movement.ToHolderId.Should().BeNull();
        movement.PerformedBy.Should().Be(staff.Id);
    }

    [Fact]
    public async Task Unassign_rejects_a_spare_asset()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        await ShouldBeConflictAsync(await UnassignAsync(client, asset.Id), Messages.InvalidAssetState);
    }

    [Fact]
    public async Task General_users_cannot_assign_or_unassign()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientAsAsync(UserRole.User);

        (await AssignAsync(client, asset.Id, holder.Id)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await UnassignAsync(client, asset.Id)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Staff_demoted_after_sign_in_cannot_assign_with_the_old_token()
    {
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var holder = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientForAsync(staff);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == staff.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.User)));

        var response = await AssignAsync(client, asset.Id, holder.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MovementsOfAsync(asset.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task Two_simultaneous_assigns_succeed_once()
    {
        var first = await factory.CreateUserAsync(UserRole.User);
        var second = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var responses = await Task.WhenAll(AssignAsync(client, asset.Id, first.Id), AssignAsync(client, asset.Id, second.Id));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).Should().Be(1);
        (await MovementsOfAsync(asset.Id)).Should().ContainSingle();
    }

    [Fact]
    public async Task A_too_long_note_is_rejected()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        (await AssignAsync(client, asset.Id, holder.Id, new string('ก', MovementRules.MaxNoteLength + 1)))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task An_asset_on_an_approved_loan_cannot_be_unassigned_or_have_its_holder_changed_until_returned()
    {
        var borrower = await factory.CreateUserAsync(UserRole.User);
        var other = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.Status = AssetStatus.InUse;
            a.HolderUserId = borrower.Id;
        });
        await factory.ExecuteAsync(async db =>
        {
            db.LoanRequests.Add(new ItAsset.Api.Modules.Loans.LoanRequest
            {
                RequesterId = borrower.Id,
                CategoryId = asset.CategoryId,
                AssetId = asset.Id,
                Purpose = "ยืม",
                StartDate = new DateOnly(2026, 11, 1),
                DueDate = new DateOnly(2026, 11, 30),
                Status = ItAsset.Api.Modules.Loans.LoanStatus.Approved,
            });
            await db.SaveChangesAsync();
        });
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);

        (await UnassignAsync(client, asset.Id)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        var transfer = await client.PostAsJsonAsync($"/api/v1/assets/{asset.Id}/transfer", new { toHolderId = other.Id }, ApiJson.Options);
        transfer.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await StoredAsync(asset.Id)).HolderUserId.Should().Be(borrower.Id);
    }
}
