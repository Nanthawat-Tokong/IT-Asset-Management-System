using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Disposals;
using ItAsset.Api.Modules.Loans;
using ItAsset.Api.Modules.Maintenance;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Disposals;

[Collection(ApiCollection.Name)]
public class DisposeAssetTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static object Body(
        string method = "DESTROY",
        string? reason = "ชำรุดเกินซ่อม",
        string? doc = "พส 12/2569",
        string? date = null,
        decimal? proceeds = null) =>
        new { method, reason, approvalDocNo = doc, disposedAt = date ?? "2026-11-01", proceeds };

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid id, object body) =>
        client.PostAsJsonAsync($"/api/v1/assets/{id}/dispose", body, ApiJson.Options);

    private Task<Asset> StoredAsync(Guid id) => factory.QueryAsync(db => db.Assets.AsNoTracking().Single(a => a.Id == id));

    [Fact]
    public async Task Dispose_locks_the_asset_clears_the_holder_and_records_the_book_value()
    {
        factory.Clock.Now = new DateTimeOffset(2026, 11, 10, 5, 0, 0, TimeSpan.Zero);
        var holder = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.Status = AssetStatus.InUse;
            a.HolderUserId = holder.Id;
            a.PurchaseDate = new DateOnly(2025, 10, 1);
            a.PurchasePrice = 30001m;
        });
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var response = await PostAsync(client, asset.Id, Body(proceeds: 500m));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var stored = await StoredAsync(asset.Id);
        stored.Status.Should().Be(AssetStatus.Disposed);
        stored.HolderUserId.Should().BeNull();
        var disposal = await factory.QueryAsync(db => db.Disposals.AsNoTracking().Single(d => d.AssetId == asset.Id));
        disposal.Method.Should().Be(DisposalMethod.Destroy);
        disposal.ApprovalDocNo.Should().Be("พส 12/2569");
        disposal.Proceeds.Should().Be(500m);
        // FY2026 in full (10,000) + 32 of 365 days of FY2027 (876.71), counting both 2026-10-01 and 2026-11-01
        disposal.BookValueAtDisposal.Should().Be(30001m - 10000m - 876.71m);
    }

    [Fact]
    public async Task Dispose_closes_open_repairs_and_loans_of_the_asset()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.Status = AssetStatus.Repair;
            a.StatusBeforeRepair = AssetStatus.InUse;
            a.HolderUserId = holder.Id;
        });
        var category = await factory.QueryAsync(db => db.AssetCategories.AsNoTracking().First());
        var loan = new LoanRequest
        {
            RequesterId = holder.Id, CategoryId = category.Id, AssetId = asset.Id, Purpose = "ใช้งาน",
            StartDate = new DateOnly(2026, 11, 1), DueDate = new DateOnly(2026, 12, 1), Status = LoanStatus.Approved,
        };
        var repair = new MaintenanceRecord
        {
            AssetId = asset.Id, Kind = MaintenanceKind.Repair, Symptom = "เสีย", Status = MaintenanceStatus.InProgress,
            ReportedBy = holder.Id, ReportedAt = factory.Clock.GetUtcNow(),
        };
        var done = new MaintenanceRecord
        {
            AssetId = asset.Id, Kind = MaintenanceKind.Repair, Symptom = "เก่า", Status = MaintenanceStatus.Resolved,
            ReportedBy = holder.Id, ReportedAt = factory.Clock.GetUtcNow(),
        };
        await factory.ExecuteAsync(async db =>
        {
            db.AddRange(loan, repair, done);
            await db.SaveChangesAsync();
        });
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        (await PostAsync(client, asset.Id, Body())).StatusCode.Should().Be(HttpStatusCode.OK);

        (await factory.QueryAsync(db => db.LoanRequests.AsNoTracking().Single(l => l.Id == loan.Id))).Status.Should().Be(LoanStatus.Cancelled);
        (await factory.QueryAsync(db => db.MaintenanceRecords.AsNoTracking().Single(m => m.Id == repair.Id))).Status.Should().Be(MaintenanceStatus.Cancelled);
        (await factory.QueryAsync(db => db.MaintenanceRecords.AsNoTracking().Single(m => m.Id == done.Id))).Status.Should().Be(MaintenanceStatus.Resolved);
    }

    [Fact]
    public async Task A_disposed_asset_is_locked_for_every_further_action()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);
        (await PostAsync(client, asset.Id, Body())).StatusCode.Should().Be(HttpStatusCode.OK);

        var again = await PostAsync(client, asset.Id, Body());
        again.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await again.ReadProblemAsync()).Detail.Should().Be(Messages.AssetDisposedLocked);

        var transfer = await client.PostAsJsonAsync($"/api/v1/assets/{asset.Id}/transfer", new { note = "x", toDepartmentId = Guid.NewGuid() }, ApiJson.Options);
        transfer.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await factory.QueryAsync(db => db.Disposals.Count())).Should().Be(1);
    }

    [Theory]
    [InlineData("BAD", "เหตุผล", "doc", "2026-11-01")]
    [InlineData("SALE", "", "doc", "2026-11-01")]
    [InlineData("SALE", "เหตุผล", "", "2026-11-01")]
    [InlineData("SALE", "เหตุผล", "doc", "2999-01-01")]
    public async Task Invalid_input_is_a_400_and_changes_nothing(string method, string reason, string doc, string date)
    {
        factory.Clock.Now = new DateTimeOffset(2026, 11, 10, 5, 0, 0, TimeSpan.Zero);
        var asset = await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var response = await PostAsync(client, asset.Id, Body(method, reason, doc, date));

        response.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest);
        (await StoredAsync(asset.Id)).Status.Should().Be(AssetStatus.Spare);
    }

    [Fact]
    public async Task A_disposal_date_must_have_a_christian_year()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var response = await PostAsync(client, asset.Id, Body(date: "1483-11-01"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors!["disposedAt"].Should().Equal(Messages.ChristianYearRequired);
        (await StoredAsync(asset.Id)).Status.Should().Be(AssetStatus.Spare);
    }

    [Fact]
    public async Task Negative_proceeds_are_refused()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        (await PostAsync(client, asset.Id, Body(proceeds: -1m))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Only_current_staff_may_dispose_and_unknown_assets_are_404()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var user = await factory.CreateClientAsAsync(UserRole.User);
        var demoted = await factory.CreateUserAsync(UserRole.Staff);
        var staleClient = await factory.CreateClientForAsync(demoted);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == demoted.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.User)));
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);

        (await PostAsync(user, asset.Id, Body())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync(staleClient, asset.Id, Body())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync(factory.CreateApiClient(), asset.Id, Body())).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await PostAsync(staff, Guid.NewGuid(), Body())).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await StoredAsync(asset.Id)).Status.Should().Be(AssetStatus.Spare);
    }

    [Fact]
    public async Task Two_simultaneous_disposals_produce_one_disposal()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var results = await Task.WhenAll(PostAsync(client, asset.Id, Body()), PostAsync(client, asset.Id, Body()));

        results.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        results.Count(r => r.StatusCode == HttpStatusCode.Conflict).Should().Be(1);
        (await factory.QueryAsync(db => db.Disposals.Count())).Should().Be(1);
    }

    [Fact]
    public async Task A_disposal_date_before_the_purchase_date_is_rejected()
    {
        factory.Clock.Now = new DateTimeOffset(2026, 11, 10, 5, 0, 0, TimeSpan.Zero);
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.Status = AssetStatus.InUse;
            a.PurchaseDate = new DateOnly(2026, 6, 1);
        });
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var response = await PostAsync(client, asset.Id, Body(date: "2026-05-31"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await StoredAsync(asset.Id)).Status.Should().Be(AssetStatus.InUse);
    }
}
