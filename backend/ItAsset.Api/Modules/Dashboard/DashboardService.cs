using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Time;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Depreciation;
using ItAsset.Api.Modules.Loans;
using ItAsset.Api.Modules.Maintenance;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Dashboard;

public sealed record StatusCountDto(AssetStatus Status, int Count);

public sealed record NameCountDto(string Name, int Count);

public sealed record DashboardSummaryDto(
    IReadOnlyList<StatusCountDto> ByStatus,
    IReadOnlyList<NameCountDto> ByCategory,
    IReadOnlyList<NameCountDto> ByDepartment,
    decimal TotalPurchaseValue,
    decimal TotalBookValue,
    int WarrantyExpiring30,
    int OpenRepairs,
    int PendingLoans);

public sealed class DashboardService(AppDbContext db, StaffGuard guard, TimeProvider timeProvider)
{
    public const string NoDepartment = "ไม่ระบุหน่วยงาน";
    private static readonly MaintenanceStatus[] OpenStatuses = [MaintenanceStatus.Open, MaintenanceStatus.InProgress, MaintenanceStatus.SentToVendor];

    public async Task<DashboardSummaryDto> GetAsync(CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        var today = BangkokTime.Today(timeProvider);
        var live = db.Assets.AsNoTracking().Where(a => a.Status != AssetStatus.Disposed);

        var statusCounts = await db.Assets.AsNoTracking().GroupBy(a => a.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var byStatus = Enum.GetValues<AssetStatus>().Select(s => new StatusCountDto(s, statusCounts.FirstOrDefault(c => c.Key == s)?.Count ?? 0)).ToList();

        var byCategory = (await live.GroupBy(a => a.Category.Name).Select(g => new NameCountDto(g.Key, g.Count())).ToListAsync(ct))
            .OrderBy(c => c.Name, StringComparer.Ordinal).ToList();
        var byDepartment = (await live.GroupBy(a => a.Department != null ? a.Department.Name : NoDepartment)
                .Select(g => new NameCountDto(g.Key, g.Count())).ToListAsync(ct))
            .OrderByDescending(c => c.Count).ThenBy(c => c.Name, StringComparer.Ordinal).ToList();

        var priced = await live.Where(a => a.PurchasePrice != null)
            .Select(a => new { a.Id, Price = a.PurchasePrice!.Value, Life = a.Category.UsefulLifeYears }).ToListAsync(ct);
        var rows = (await db.DepreciationRows.AsNoTracking().Where(r => live.Any(a => a.Id == r.AssetId)).ToListAsync(ct))
            .GroupBy(r => r.AssetId).ToDictionary(g => g.Key, g => g.OrderBy(r => r.FiscalYear).ToList());
        var bookValue = priced.Sum(a =>
        {
            var accumulated = rows.TryGetValue(a.Id, out var r) ? DepreciationService.AccumulatedAt(r, a.Life, a.Price, today) : 0m;
            return Math.Max(a.Price - accumulated, Math.Min(a.Price, 1m));
        });

        return new DashboardSummaryDto(
            byStatus,
            byCategory,
            byDepartment,
            priced.Sum(a => a.Price),
            bookValue,
            await live.CountAsync(a => a.WarrantyEnd != null && a.WarrantyEnd >= today && a.WarrantyEnd <= today.AddDays(30), ct),
            await db.MaintenanceRecords.CountAsync(m => m.Kind == MaintenanceKind.Repair && OpenStatuses.Contains(m.Status), ct),
            await db.LoanRequests.CountAsync(l => l.Status == LoanStatus.Pending, ct));
    }
}
