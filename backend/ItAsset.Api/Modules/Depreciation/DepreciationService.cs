using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Depreciation;

public sealed record DepreciationRowDto(
    int FiscalYear,
    int FiscalYearBe,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal Amount,
    decimal AccumulatedEnd,
    decimal BookValueEnd);

public sealed record DepreciationDto(
    Guid AssetId,
    decimal? PurchasePrice,
    DateOnly AsOf,
    decimal AccumulatedDepreciation,
    decimal? BookValue,
    IReadOnlyList<DepreciationRowDto> Schedule);

public sealed class DepreciationService(AppDbContext db, StaffGuard guard, TimeProvider timeProvider)
{
    private const int BuddhistEraOffset = 543;

    public async Task<DepreciationDto> GetAsync(Guid assetId, CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        var asset = await db.Assets.AsNoTracking()
            .Where(a => a.Id == assetId)
            .Select(a => new { a.PurchasePrice, Life = a.Category.UsefulLifeYears })
            .SingleOrDefaultAsync(ct) ?? throw new NotFoundException();

        var rows = await db.DepreciationRows.AsNoTracking()
            .Where(r => r.AssetId == assetId).OrderBy(r => r.FiscalYear).ToListAsync(ct);
        var asOf = BangkokTime.Today(timeProvider);
        var accumulated = AccumulatedAt(rows, asset.Life, asset.PurchasePrice, asOf);
        decimal? bookValue = asset.PurchasePrice is { } price ? Math.Max(price - accumulated, Math.Min(price, 1m)) : null;

        return new DepreciationDto(
            assetId,
            asset.PurchasePrice,
            asOf,
            accumulated,
            bookValue,
            rows.Select(r => new DepreciationRowDto(
                r.FiscalYear, r.FiscalYear + BuddhistEraOffset, r.PeriodStart, r.PeriodEnd, r.Amount, r.AccumulatedEnd, r.BookValueEnd)).ToList());
    }

    /// <summary>Accumulated depreciation on a day: whole past years from the view plus the running year, accrued daily.</summary>
    internal static decimal AccumulatedAt(IReadOnlyList<DepreciationRow> rows, int life, decimal? price, DateOnly asOf)
    {
        decimal accumulated = 0;
        foreach (var row in rows)
        {
            if (asOf >= row.PeriodEnd)
            {
                accumulated = row.AccumulatedEnd;
                continue;
            }

            if (asOf >= row.PeriodStart && price is { } p && life > 0)
            {
                var fyStart = new DateOnly(row.FiscalYear - 1, 10, 1);
                var fyDays = new DateOnly(row.FiscalYear, 9, 30).DayNumber - fyStart.DayNumber + 1;
                var elapsed = asOf.DayNumber - row.PeriodStart.DayNumber + 1;
                var accrued = (p - 1m) / life * elapsed / fyDays;
                accumulated += Math.Min(row.Amount, Math.Round(accrued, 2));
            }

            break;
        }

        return accumulated;
    }
}
