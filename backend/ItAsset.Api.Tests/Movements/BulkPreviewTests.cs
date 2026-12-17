using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Loans;
using ItAsset.Api.Modules.Movements;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Movements;

[Collection(ApiCollection.Name)]
public class BulkPreviewTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static readonly string[] Kinds = ["transfer", "assign", "unassign"];

    internal static Task<HttpResponseMessage> PostAsync(HttpClient client, string path, object body) =>
        client.PostAsJsonAsync($"/api/v1/assets/bulk/{path}", body, ApiJson.Options);

    private async Task<int> MovementCountAsync() => await factory.QueryAsync(db => db.AssetMovements.Count());

    [Fact]
    public async Task Anonymous_user_and_plain_user_cannot_preview()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var anonymous = factory.CreateApiClient();
        var user = await factory.CreateClientAsAsync(UserRole.User);
        foreach (var kind in Kinds)
        {
            var body = new { assetIds = new[] { asset.Id } };
            (await PostAsync(anonymous, $"{kind}/preview", body)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await PostAsync(user, $"{kind}/preview", body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task Disabled_staff_and_staff_who_must_change_password_are_refused()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var place = await factory.Data.CreateLocationAsync("L2");
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var disabled = await factory.CreateClientForAsync(staff);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == staff.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false)));
        var mustChange = await factory.CreateClientForAsync(await factory.CreateUserAsync(UserRole.Staff, mustChangePassword: true));

        var body = new { assetIds = new[] { asset.Id }, toLocationId = place.Id };
        (await PostAsync(disabled, "transfer/preview", body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync(mustChange, "transfer/preview", body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Admin_can_preview()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var place = await factory.Data.CreateLocationAsync("L2");
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        var response = await PostAsync(admin, "transfer/preview", new { assetIds = new[] { asset.Id }, toLocationId = place.Id });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Request_level_errors_reject_the_whole_batch()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var closedPlace = await factory.Data.CreateLocationAsync("L9", isActive: false);
        var closedDepartment = await factory.Data.CreateDepartmentAsync("D9", isActive: false);
        var closedUser = await factory.CreateUserAsync(UserRole.User, isActive: false);
        var place = await factory.Data.CreateLocationAsync("L2");
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var ids = new[] { asset.Id };
        var tooMany = Enumerable.Range(0, MovementRules.MaxBulkAssets + 1).Select(_ => Guid.NewGuid()).ToArray();
        var longNote = new string('ก', MovementRules.MaxNoteLength + 1);
        var before = await MovementCountAsync();

        var cases = new (string Path, object Body, string Field, string Message)[]
        {
            ("transfer/preview", new { assetIds = Array.Empty<Guid>(), toLocationId = place.Id }, "assetIds", Messages.BulkEmpty),
            ("transfer/preview", new { assetIds = tooMany, toLocationId = place.Id }, "assetIds", Messages.BulkTooMany),
            ("transfer/preview", new { assetIds = ids }, "toLocationId", Messages.BulkTransferTargetRequired),
            ("assign/preview", new { assetIds = ids }, "holderId", Messages.HolderRequired),
            ("transfer/preview", new { assetIds = ids, toLocationId = closedPlace.Id }, "toLocationId", Messages.TargetNotFound),
            ("transfer/preview", new { assetIds = ids, toDepartmentId = closedDepartment.Id }, "toDepartmentId", Messages.TargetNotFound),
            ("assign/preview", new { assetIds = ids, holderId = closedUser.Id }, "holderId", Messages.TargetNotFound),
            ("unassign/preview", new { assetIds = ids, note = longNote }, "note", ""),
        };

        foreach (var (path, body, field, message) in cases)
        {
            var response = await PostAsync(staff, path, body);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest, $"{path} {field}");
            var problem = await response.ReadProblemAsync();
            problem.Errors.Should().ContainKey(field);
            if (message != "")
            {
                problem.Errors![field].Should().Contain(message);
            }
        }

        (await MovementCountAsync()).Should().Be(before);
    }

    [Fact]
    public async Task Duplicate_ids_are_listed_once()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var place = await factory.Data.CreateLocationAsync("L2");
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);

        var result = await (await PostAsync(staff, "transfer/preview",
            new { assetIds = new[] { asset.Id, asset.Id, asset.Id }, toLocationId = place.Id })).ReadJsonAsync<BulkResult>();

        result.Items.Should().ContainSingle();
        result.Succeeded.Should().Be(1);
    }

    [Fact]
    public async Task Preview_lists_from_and_to_for_every_asset_that_passes()
    {
        var holder = await factory.CreateUserAsync(UserRole.User, fullName: "สมชาย ใจดี");
        var department = await factory.Data.CreateDepartmentAsync("D1", "ฝ่ายไอที");
        var inUse = await factory.Data.CreateAssetAsync(a =>
        {
            a.Status = AssetStatus.InUse;
            a.HolderUserId = holder.Id;
            a.DepartmentId = department.Id;
        });
        var spare1 = await factory.Data.CreateAssetAsync();
        var spare2 = await factory.Data.CreateAssetAsync();
        var target = await factory.Data.CreateLocationAsync("L2");
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);

        var result = await (await PostAsync(staff, "transfer/preview",
            new { assetIds = new[] { inUse.Id, spare1.Id, spare2.Id }, toLocationId = target.Id })).ReadJsonAsync<BulkResult>();

        result.Succeeded.Should().Be(3);
        result.Skipped.Should().Be(0);
        var first = result.Items[0];
        first.Ok.Should().BeTrue();
        first.AssetCode.Should().Be(inUse.AssetCode);
        first.Description.Should().Be("HP ProDesk 400 G9");
        first.From.Should().Be(new BulkPlace("สถานที่ L1", "ฝ่ายไอที", "สมชาย ใจดี", AssetStatus.InUse));
        first.To.Should().Be(new BulkPlace(target.Name, "ฝ่ายไอที", "สมชาย ใจดี", AssetStatus.InUse));
    }

    [Fact]
    public async Task Preview_explains_every_kind_of_skip()
    {
        var target = await factory.Data.CreateLocationAsync("L2");
        var ok = await factory.Data.CreateAssetAsync();
        var repair = await factory.Data.CreateAssetAsync(a => a.Status = AssetStatus.Repair);
        var disposed = await factory.Data.CreateAssetAsync(a => a.Status = AssetStatus.Disposed);
        var alreadyThere = await factory.Data.CreateAssetAsync(a => a.LocationId = target.Id);
        var missing = Guid.NewGuid();
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);

        var result = await (await PostAsync(staff, "transfer/preview", new
        {
            assetIds = new[] { ok.Id, repair.Id, disposed.Id, missing, alreadyThere.Id },
            toLocationId = target.Id,
        })).ReadJsonAsync<BulkResult>();

        result.Succeeded.Should().Be(1);
        result.Skipped.Should().Be(4);
        result.Items.Select(i => (i.Ok, i.Reason)).Should().Equal(
            (true, null),
            (false, Messages.BulkInRepair),
            (false, Messages.AssetDisposedLocked),
            (false, Messages.BulkAssetNotFound),
            (false, Messages.BulkAlreadyThere));
        result.Items[3].AssetCode.Should().BeNull();
        result.Items[3].From.Should().BeNull();
        result.Items.Where(i => !i.Ok).Should().OnlyContain(i => i.To == null);
    }

    [Fact]
    public async Task Preview_writes_nothing()
    {
        var target = await factory.Data.CreateLocationAsync("L2");
        var holder = await factory.CreateUserAsync(UserRole.User);
        var a = await factory.Data.CreateAssetAsync();
        var b = await factory.Data.CreateAssetAsync(x =>
        {
            x.Status = AssetStatus.InUse;
            x.HolderUserId = holder.Id;
        });
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var snapshot = () => factory.QueryAsync(db => (
            db.Assets.AsNoTracking().OrderBy(x => x.Id).Select(x => x.RowVersion).ToList(),
            db.AssetMovements.Count(),
            db.AuditLogs.Count()));
        var before = await snapshot();

        (await PostAsync(staff, "transfer/preview", new { assetIds = new[] { a.Id, b.Id }, toLocationId = target.Id })).EnsureSuccessStatusCode();
        (await PostAsync(staff, "assign/preview", new { assetIds = new[] { a.Id }, holderId = holder.Id })).EnsureSuccessStatusCode();
        (await PostAsync(staff, "unassign/preview", new { assetIds = new[] { b.Id } })).EnsureSuccessStatusCode();

        var after = await snapshot();
        after.Item1.Should().Equal(before.Item1);
        after.Item2.Should().Be(before.Item2);
        after.Item3.Should().Be(before.Item3);
    }

    [Fact]
    public async Task Assign_preview_passes_only_spare_assets_without_a_holder()
    {
        var holder = await factory.CreateUserAsync(UserRole.User, fullName: "สมหญิง");
        var spare = await factory.Data.CreateAssetAsync();
        var inUse = await factory.Data.CreateAssetAsync(a =>
        {
            a.Status = AssetStatus.InUse;
            a.HolderUserId = holder.Id;
        });
        var repair = await factory.Data.CreateAssetAsync(a => a.Status = AssetStatus.Repair);
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);

        var result = await (await PostAsync(staff, "assign/preview",
            new { assetIds = new[] { spare.Id, inUse.Id, repair.Id }, holderId = holder.Id })).ReadJsonAsync<BulkResult>();

        result.Items.Select(i => i.Reason).Should().Equal(
            null,
            "มอบหมายได้เฉพาะเครื่องสำรอง (สถานะปัจจุบัน: ใช้งาน)",
            "มอบหมายได้เฉพาะเครื่องสำรอง (สถานะปัจจุบัน: ซ่อม)");
        result.Items[0].To.Should().Be(new BulkPlace("สถานที่ L1", null, "สมหญิง", AssetStatus.InUse));
    }

    [Fact]
    public async Task Unassign_preview_sends_loaned_assets_to_the_loans_page()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var inUse = await factory.Data.CreateAssetAsync(a =>
        {
            a.Status = AssetStatus.InUse;
            a.HolderUserId = holder.Id;
        });
        var loaned = await factory.Data.CreateAssetAsync(a =>
        {
            a.Status = AssetStatus.InUse;
            a.HolderUserId = holder.Id;
        });
        await factory.ExecuteAsync(async db =>
        {
            db.LoanRequests.Add(new LoanRequest
            {
                RequesterId = holder.Id,
                CategoryId = loaned.CategoryId,
                AssetId = loaned.Id,
                Purpose = "ยืม",
                StartDate = new DateOnly(2026, 11, 1),
                DueDate = new DateOnly(2026, 11, 30),
                Status = LoanStatus.Approved,
            });
            await db.SaveChangesAsync();
        });
        var spare = await factory.Data.CreateAssetAsync();
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);

        var result = await (await PostAsync(staff, "unassign/preview",
            new { assetIds = new[] { inUse.Id, loaned.Id, spare.Id } })).ReadJsonAsync<BulkResult>();

        result.Items.Select(i => i.Reason).Should().Equal(null, Messages.BulkOnLoan, Messages.BulkNoHolder);
        result.Items[0].To.Should().Be(new BulkPlace("สถานที่ L1", null, null, AssetStatus.Spare));
    }

    [Fact]
    public async Task Items_come_back_in_the_order_they_were_sent()
    {
        var target = await factory.Data.CreateLocationAsync("L2");
        var assets = new List<Asset>();
        for (var i = 0; i < 5; i++)
        {
            assets.Add(await factory.Data.CreateAssetAsync());
        }

        var order = new[] { assets[3].Id, assets[0].Id, assets[4].Id, assets[1].Id, assets[2].Id };
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);

        var result = await (await PostAsync(staff, "transfer/preview", new { assetIds = order, toLocationId = target.Id }))
            .ReadJsonAsync<BulkResult>();

        result.Items.Select(i => i.AssetId).Should().Equal(order);
    }
}
