using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Movements;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ItAsset.Api.Tests.Movements;

[Collection(ApiCollection.Name)]
public class BulkExecuteTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string path, object body) =>
        BulkPreviewTests.PostAsync(client, path, body);

    private static async Task<BulkResult> ExecuteAsync(HttpClient client, string kind, object body)
    {
        var response = await PostAsync(client, kind, body);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.ReadJsonAsync<BulkResult>();
    }

    private Task<Asset> StoredAsync(Guid id) => factory.QueryAsync(db => db.Assets.AsNoTracking().Single(a => a.Id == id));

    private Task<List<AssetMovement>> MovementsOfAsync(Guid id) =>
        factory.QueryAsync(db => db.AssetMovements.AsNoTracking().Where(m => m.AssetId == id).ToList());

    private async Task<List<Asset>> AssetsAsync(int count, Action<Asset>? customize = null)
    {
        var list = new List<Asset>();
        for (var i = 0; i < count; i++)
        {
            list.Add(await factory.Data.CreateAssetAsync(customize));
        }

        return list;
    }

    [Fact]
    public async Task Bulk_transfer_moves_every_passing_asset_and_keeps_holders()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var assets = await AssetsAsync(3, a =>
        {
            a.Status = AssetStatus.InUse;
            a.HolderUserId = holder.Id;
        });
        var place = await factory.Data.CreateLocationAsync("L2");
        var department = await factory.Data.CreateDepartmentAsync();
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);

        var result = await ExecuteAsync(client, "transfer",
            new { assetIds = assets.Select(a => a.Id), toLocationId = place.Id, toDepartmentId = department.Id, note = "ย้ายทั้งห้อง" });

        result.Succeeded.Should().Be(3);
        foreach (var asset in assets)
        {
            var stored = await StoredAsync(asset.Id);
            stored.LocationId.Should().Be(place.Id);
            stored.DepartmentId.Should().Be(department.Id);
            stored.HolderUserId.Should().Be(holder.Id);
            stored.Status.Should().Be(AssetStatus.InUse);
            var movement = (await MovementsOfAsync(asset.Id)).Should().ContainSingle().Subject;
            movement.Type.Should().Be(MovementType.Transfer);
            movement.Note.Should().Be("ย้ายทั้งห้อง");
            movement.PerformedBy.Should().Be(staff.Id);
            movement.FromLocationId.Should().Be(asset.LocationId);
            movement.ToLocationId.Should().Be(place.Id);
            movement.FromHolderId.Should().Be(holder.Id);
            movement.ToHolderId.Should().Be(holder.Id);
        }
    }

    [Fact]
    public async Task Partial_success_changes_only_the_assets_that_pass()
    {
        var place = await factory.Data.CreateLocationAsync("L2");
        var ok1 = await factory.Data.CreateAssetAsync();
        var ok2 = await factory.Data.CreateAssetAsync();
        var repair = await factory.Data.CreateAssetAsync(a => a.Status = AssetStatus.Repair);
        var disposed = await factory.Data.CreateAssetAsync(a => a.Status = AssetStatus.Disposed);
        var there = await factory.Data.CreateAssetAsync(a => a.LocationId = place.Id);
        var skipped = new[] { repair, disposed, there };
        var before = await factory.QueryAsync(db => db.Assets.AsNoTracking().Where(a => skipped.Select(s => s.Id).Contains(a.Id))
            .OrderBy(a => a.Id).Select(a => new { a.LocationId, a.DepartmentId, a.HolderUserId, a.Status, a.RowVersion }).ToList());
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var result = await ExecuteAsync(client, "transfer",
            new { assetIds = new[] { ok1.Id, repair.Id, ok2.Id, disposed.Id, there.Id }, toLocationId = place.Id });

        result.Succeeded.Should().Be(2);
        result.Skipped.Should().Be(3);
        result.Items.Select(i => i.Ok).Should().Equal(true, false, true, false, false);
        (await StoredAsync(ok1.Id)).LocationId.Should().Be(place.Id);
        (await StoredAsync(ok2.Id)).LocationId.Should().Be(place.Id);
        var after = await factory.QueryAsync(db => db.Assets.AsNoTracking().Where(a => skipped.Select(s => s.Id).Contains(a.Id))
            .OrderBy(a => a.Id).Select(a => new { a.LocationId, a.DepartmentId, a.HolderUserId, a.Status, a.RowVersion }).ToList());
        after.Should().Equal(before);
        foreach (var asset in skipped)
        {
            (await MovementsOfAsync(asset.Id)).Should().BeEmpty();
        }
    }

    [Fact]
    public async Task Each_changed_asset_gets_its_own_audit_rows()
    {
        var place = await factory.Data.CreateLocationAsync("L2");
        var changed = await AssetsAsync(2);
        var repair = await factory.Data.CreateAssetAsync(a => a.Status = AssetStatus.Repair);
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);
        var since = await factory.QueryAsync(db => db.AuditLogs.Max(l => (long?)l.Id) ?? 0);

        await ExecuteAsync(client, "transfer", new { assetIds = new[] { changed[0].Id, repair.Id, changed[1].Id }, toLocationId = place.Id });

        var rows = await factory.QueryAsync(db => db.AuditLogs.AsNoTracking().Where(l => l.Id > since).ToList());
        foreach (var asset in changed)
        {
            var assetRows = rows.Where(r => r.EntityType == nameof(Asset) && r.EntityId == asset.Id.ToString()).ToList();
            var update = assetRows.Should().ContainSingle().Subject;
            update.Action.Should().Be(AuditAction.Update);
            update.UserId.Should().Be(staff.Id);
            update.Before.Should().Contain(asset.LocationId.ToString());
            update.After.Should().Contain(place.Id.ToString());
            rows.Where(r => r.EntityType == nameof(AssetMovement) && r.Action == AuditAction.Create && r.After!.Contains(asset.Id.ToString()))
                .Should().ContainSingle().Which.UserId.Should().Be(staff.Id);
        }

        rows.Should().NotContain(r => r.EntityId == repair.Id.ToString() || (r.After != null && r.After.Contains(repair.Id.ToString())));
    }

    [Fact]
    public async Task Bulk_assign_gives_all_spares_to_one_holder()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var assets = await AssetsAsync(3);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var result = await ExecuteAsync(client, "assign", new { assetIds = assets.Select(a => a.Id), holderId = holder.Id });

        result.Succeeded.Should().Be(3);
        foreach (var asset in assets)
        {
            var stored = await StoredAsync(asset.Id);
            stored.Status.Should().Be(AssetStatus.InUse);
            stored.HolderUserId.Should().Be(holder.Id);
            (await MovementsOfAsync(asset.Id)).Should().ContainSingle().Which.Type.Should().Be(MovementType.Assign);
        }
    }

    [Fact]
    public async Task Bulk_unassign_returns_assets_to_spare()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var assets = await AssetsAsync(3, a =>
        {
            a.Status = AssetStatus.InUse;
            a.HolderUserId = holder.Id;
        });
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var result = await ExecuteAsync(client, "unassign", new { assetIds = assets.Select(a => a.Id), note = "คืนเครื่อง" });

        result.Succeeded.Should().Be(3);
        foreach (var asset in assets)
        {
            var stored = await StoredAsync(asset.Id);
            stored.Status.Should().Be(AssetStatus.Spare);
            stored.HolderUserId.Should().BeNull();
            var movement = (await MovementsOfAsync(asset.Id)).Should().ContainSingle().Subject;
            movement.Type.Should().Be(MovementType.Unassign);
            movement.FromHolderId.Should().Be(holder.Id);
            movement.ToHolderId.Should().BeNull();
        }
    }

    [Fact]
    public async Task Execute_rechecks_each_asset_and_skips_one_that_changed_after_preview()
    {
        var place = await factory.Data.CreateLocationAsync("L2");
        var assets = await AssetsAsync(3);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        var body = new { assetIds = assets.Select(a => a.Id), toLocationId = place.Id };
        (await (await PostAsync(client, "transfer/preview", body)).ReadJsonAsync<BulkResult>()).Succeeded.Should().Be(3);
        await factory.ExecuteAsync(async db =>
            await db.Assets.Where(a => a.Id == assets[1].Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, AssetStatus.Repair)));

        var result = await ExecuteAsync(client, "transfer", body);

        result.Items.Select(i => i.Reason).Should().Equal(null, Messages.BulkInRepair, null);
        (await StoredAsync(assets[1].Id)).LocationId.Should().Be(assets[1].LocationId);
    }

    [Fact]
    public async Task Execute_skips_an_asset_updated_by_someone_else_and_carries_on()
    {
        await using var host = new RaceHost(factory);
        var place = await factory.Data.CreateLocationAsync("L2");
        var first = await factory.Data.CreateAssetAsync();
        var second = await factory.Data.CreateAssetAsync();
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var session = await host.LoginAsync(staff.Username);
        var client = host.Client(session.AccessToken);
        var gate = host.Sql.Arm(RaceHost.UpdatesAsset);

        var execute = PostAsync(client, "transfer", new { assetIds = new[] { first.Id, second.Id }, toLocationId = place.Id });
        await gate.Reached;
        await factory.ExecuteAsync(async db =>
            await db.Assets.Where(a => a.Id == first.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.Notes, "แก้โดยคนอื่น")));
        gate.Open();

        var response = await execute;
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.ReadJsonAsync<BulkResult>();
        result.Items.Select(i => (i.Ok, i.Reason)).Should().Equal((false, Messages.ConcurrencyConflict), (true, null));
        (await StoredAsync(first.Id)).LocationId.Should().Be(first.LocationId);
        (await MovementsOfAsync(first.Id)).Should().BeEmpty();
        (await StoredAsync(second.Id)).LocationId.Should().Be(place.Id);
    }

    [Fact]
    public async Task Execute_skips_an_asset_whose_save_fails_for_another_reason_and_carries_on()
    {
        var place = await factory.Data.CreateLocationAsync("L2");
        var first = await factory.Data.CreateAssetAsync();
        var broken = await factory.Data.CreateAssetAsync();
        var last = await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        // A database error that is not a concurrency conflict, raised only for the middle asset.
        await factory.ExecuteAsync(async db => await db.Database.ExecuteSqlRawAsync($"""
            CREATE FUNCTION bulk_test_fail() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'forced failure'; END $$;
            CREATE TRIGGER bulk_test_fail BEFORE UPDATE ON assets FOR EACH ROW
            WHEN (OLD.id = '{broken.Id}') EXECUTE FUNCTION bulk_test_fail();
            """));
        try
        {
            var result = await ExecuteAsync(client, "transfer",
                new { assetIds = new[] { first.Id, broken.Id, last.Id }, toLocationId = place.Id });

            result.Items.Select(i => (i.Ok, i.Reason)).Should().Equal((true, null), (false, Messages.BulkItemFailed), (true, null));
            result.Items[1].AssetCode.Should().Be(broken.AssetCode);
            (await StoredAsync(first.Id)).LocationId.Should().Be(place.Id);
            (await StoredAsync(last.Id)).LocationId.Should().Be(place.Id);
            (await StoredAsync(broken.Id)).LocationId.Should().Be(broken.LocationId);
            (await MovementsOfAsync(broken.Id)).Should().BeEmpty();
        }
        finally
        {
            await factory.ExecuteAsync(async db => await db.Database.ExecuteSqlRawAsync(
                "DROP TRIGGER IF EXISTS bulk_test_fail ON assets; DROP FUNCTION IF EXISTS bulk_test_fail();"));
        }
    }

    [Fact]
    public async Task Executing_the_same_batch_twice_changes_nothing_the_second_time()
    {
        var place = await factory.Data.CreateLocationAsync("L2");
        var holder = await factory.CreateUserAsync(UserRole.User);
        var toMove = await AssetsAsync(2);
        var toAssign = await AssetsAsync(2);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        var transfer = new { assetIds = toMove.Select(a => a.Id), toLocationId = place.Id };
        var assign = new { assetIds = toAssign.Select(a => a.Id), holderId = holder.Id };
        await ExecuteAsync(client, "transfer", transfer);
        await ExecuteAsync(client, "assign", assign);
        var movements = await factory.QueryAsync(db => db.AssetMovements.Count());

        var again = await ExecuteAsync(client, "transfer", transfer);
        var againAssign = await ExecuteAsync(client, "assign", assign);

        again.Items.Should().OnlyContain(i => !i.Ok && i.Reason == Messages.BulkAlreadyThere);
        againAssign.Items.Should().OnlyContain(i => !i.Ok && i.Reason == "มอบหมายได้เฉพาะเครื่องสำรอง (สถานะปัจจุบัน: ใช้งาน)");
        (await factory.QueryAsync(db => db.AssetMovements.Count())).Should().Be(movements);
    }

    [Fact]
    public async Task All_skipped_is_still_200()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var result = await ExecuteAsync(client, "assign", new { assetIds = new[] { Guid.NewGuid(), Guid.NewGuid() }, holderId = holder.Id });

        result.Succeeded.Should().Be(0);
        result.Skipped.Should().Be(2);
        result.Items.Should().OnlyContain(i => i.Reason == Messages.BulkAssetNotFound);
    }

    [Fact]
    public async Task Two_hundred_assets_finish_in_under_10_seconds()
    {
        var place = await factory.Data.CreateLocationAsync("L2");
        var first = await factory.Data.CreateAssetAsync();
        var ids = new List<Guid> { first.Id };
        await factory.ExecuteAsync(async db =>
        {
            for (var i = 1; i < MovementRules.MaxBulkAssets; i++)
            {
                var copy = new Asset
                {
                    AssetCode = $"BULK-{i:D4}",
                    CategoryId = first.CategoryId,
                    LocationId = first.LocationId,
                    Brand = "HP",
                    Model = "ProDesk",
                    Status = AssetStatus.Spare,
                };
                db.Assets.Add(copy);
                ids.Add(copy.Id);
            }

            await db.SaveChangesAsync();
        });
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var watch = Stopwatch.StartNew();
        var result = await ExecuteAsync(client, "transfer", new { assetIds = ids, toLocationId = place.Id });
        watch.Stop();

        result.Succeeded.Should().Be(MovementRules.MaxBulkAssets);
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Plain_user_cannot_execute_and_nothing_changes()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync();
        var place = await factory.Data.CreateLocationAsync("L2");
        var user = await factory.CreateClientAsAsync(UserRole.User);

        (await PostAsync(user, "transfer", new { assetIds = new[] { asset.Id }, toLocationId = place.Id })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync(user, "assign", new { assetIds = new[] { asset.Id }, holderId = holder.Id })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync(user, "unassign", new { assetIds = new[] { asset.Id } })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MovementsOfAsync(asset.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task Execute_refuses_an_inactive_target_for_the_whole_batch()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var closed = await factory.Data.CreateLocationAsync("L9", isActive: false);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var response = await PostAsync(client, "transfer", new { assetIds = new[] { asset.Id }, toLocationId = closed.Id });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors!["toLocationId"].Should().Contain(Messages.TargetNotFound);
        (await MovementsOfAsync(asset.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task Execute_finishes_every_asset_even_when_the_browser_has_gone_away()
    {
        var assets = await AssetsAsync(3);
        var place = await factory.Data.CreateLocationAsync("L2");
        var staff = await factory.CreateUserAsync(UserRole.Staff);

        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", staff.Id.ToString()), new Claim("role", "STAFF")], "test")),
            RequestServices = scope.ServiceProvider,
        };
        var service = scope.ServiceProvider.GetRequiredService<BulkMovementsService>();
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();

        // The request token is already cancelled, as when the tab is closed mid-run: the confirmed batch still runs to the end.
        var result = await service.ExecuteTransferAsync(new BulkTransferRequest(assets.Select(a => a.Id).ToList(), place.Id, null, null), aborted.Token);

        result.Succeeded.Should().Be(3);
        foreach (var asset in assets)
        {
            (await StoredAsync(asset.Id)).LocationId.Should().Be(place.Id);
        }
    }
}
