using System.Net;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Dashboard;
using ItAsset.Api.Modules.Loans;
using ItAsset.Api.Modules.Maintenance;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;

namespace ItAsset.Api.Tests.Dashboard;

[Collection(ApiCollection.Name)]
public class DashboardTests(ApiFactory factory) : IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        factory.Clock.Now = new DateTimeOffset(2026, 12, 31, 5, 0, 0, TimeSpan.Zero);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static readonly DateOnly Today = new(2026, 12, 31);

    [Fact]
    public async Task The_summary_counts_values_and_work_queues_and_leaves_disposed_assets_out_of_the_live_figures()
    {
        var pc = await factory.Data.CreateCategoryAsync("PC");
        var nb = await factory.Data.CreateCategoryAsync("NB");
        var dept = await factory.Data.CreateDepartmentAsync();
        var requester = await factory.CreateUserAsync(UserRole.User);
        // book value today: 30,001 - (10,000 + 2,520.55) = 17,480.45
        var a1 = await factory.Data.CreateAssetAsync(a =>
        {
            a.CategoryId = pc.Id; a.DepartmentId = dept.Id; a.Status = AssetStatus.InUse; a.HolderUserId = requester.Id;
            a.PurchaseDate = new DateOnly(2025, 10, 1); a.PurchasePrice = 30001m; a.WarrantyEnd = Today.AddDays(10);
        });
        await factory.Data.CreateAssetAsync(a => { a.CategoryId = nb.Id; a.Status = AssetStatus.Spare; a.PurchasePrice = 1000m; a.WarrantyEnd = Today.AddDays(31); });
        await factory.Data.CreateAssetAsync(a => { a.CategoryId = pc.Id; a.Status = AssetStatus.Disposed; a.PurchasePrice = 5000m; a.WarrantyEnd = Today.AddDays(2); });
        await factory.ExecuteAsync(async db =>
        {
            db.MaintenanceRecords.Add(new MaintenanceRecord { AssetId = a1.Id, Kind = MaintenanceKind.Repair, Symptom = "x", Status = MaintenanceStatus.Open, ReportedBy = requester.Id, ReportedAt = factory.Clock.GetUtcNow() });
            db.MaintenanceRecords.Add(new MaintenanceRecord { AssetId = a1.Id, Kind = MaintenanceKind.Repair, Symptom = "y", Status = MaintenanceStatus.Resolved, ReportedBy = requester.Id, ReportedAt = factory.Clock.GetUtcNow() });
            db.LoanRequests.Add(new LoanRequest { RequesterId = requester.Id, CategoryId = pc.Id, Purpose = "p", StartDate = Today, DueDate = Today.AddDays(2), Status = LoanStatus.Pending });
            db.LoanRequests.Add(new LoanRequest { RequesterId = requester.Id, CategoryId = pc.Id, Purpose = "q", StartDate = Today, DueDate = Today.AddDays(2), Status = LoanStatus.Rejected });
            await db.SaveChangesAsync();
        });
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var dto = await (await client.GetAsync("/api/v1/dashboard/summary")).ReadJsonAsync<DashboardSummaryDto>();

        dto.ByStatus.Should().BeEquivalentTo([
            new StatusCountDto(AssetStatus.InUse, 1), new StatusCountDto(AssetStatus.Spare, 1),
            new StatusCountDto(AssetStatus.Repair, 0), new StatusCountDto(AssetStatus.Disposed, 1)]);
        dto.ByCategory.Should().BeEquivalentTo([new NameCountDto("ประเภท NB", 1), new NameCountDto("ประเภท PC", 1)]);
        dto.ByDepartment.Should().BeEquivalentTo([new NameCountDto("ฝ่ายทดสอบ", 1), new NameCountDto("ไม่ระบุหน่วยงาน", 1)]);
        dto.TotalPurchaseValue.Should().Be(31001m);
        dto.TotalBookValue.Should().Be(17480.45m + 1000m);
        dto.WarrantyExpiring30.Should().Be(1);
        dto.OpenRepairs.Should().Be(1);
        dto.PendingLoans.Should().Be(1);
    }

    [Fact]
    public async Task An_empty_system_gives_zeros_not_errors()
    {
        var client = await factory.CreateClientAsAsync(UserRole.Admin);

        var dto = await (await client.GetAsync("/api/v1/dashboard/summary")).ReadJsonAsync<DashboardSummaryDto>();

        dto.TotalPurchaseValue.Should().Be(0m);
        dto.TotalBookValue.Should().Be(0m);
        dto.ByStatus.Should().HaveCount(4).And.OnlyContain(s => s.Count == 0);
    }

    [Fact]
    public async Task Only_current_staff_may_read_it()
    {
        var user = await factory.CreateClientAsAsync(UserRole.User);
        var demoted = await factory.CreateUserAsync(UserRole.Staff);
        var stale = await factory.CreateClientForAsync(demoted);
        await factory.ExecuteAsync(async db =>
            await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ExecuteUpdateAsync(
                db.Users.Where(u => u.Id == demoted.Id), s => s.SetProperty(u => u.Role, UserRole.User)));

        (await user.GetAsync("/api/v1/dashboard/summary")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await stale.GetAsync("/api/v1/dashboard/summary")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await factory.CreateApiClient().GetAsync("/api/v1/dashboard/summary")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
