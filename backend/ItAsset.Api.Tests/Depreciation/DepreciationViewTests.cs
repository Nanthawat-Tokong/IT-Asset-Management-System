using ItAsset.Api.Modules.Depreciation;
using ItAsset.Api.Modules.Disposals;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Depreciation;

[Collection(ApiCollection.Name)]
public class DepreciationViewTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<List<DepreciationRow>> RowsAsync(Guid assetId) =>
        await factory.QueryAsync(db => db.DepreciationRows.AsNoTracking()
            .Where(r => r.AssetId == assetId).OrderBy(r => r.FiscalYear).ToList());

    [Fact]
    public async Task A_purchase_on_the_first_day_of_a_fiscal_year_depreciates_in_equal_yearly_steps()
    {
        // base 30,000 over 3 years = 10,000 a year. 2025-10-01 is the first day of fiscal year 2026.
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.PurchaseDate = new DateOnly(2025, 10, 1);
            a.PurchasePrice = 30001m;
        });

        var rows = await RowsAsync(asset.Id);

        rows.Select(r => r.FiscalYear).Should().Equal(2026, 2027, 2028);
        rows.Select(r => r.Amount).Should().Equal(10000m, 10000m, 10000m);
        rows[^1].AccumulatedEnd.Should().Be(30000m);
        rows[^1].BookValueEnd.Should().Be(1m);
    }

    [Fact]
    public async Task The_first_year_is_counted_by_days_and_the_last_year_stops_at_the_floor_of_one_baht()
    {
        // 2026-04-01 .. 2026-09-30 is 183 of 365 days: 10,000 * 183 / 365 = 5,013.70
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.PurchaseDate = new DateOnly(2026, 4, 1);
            a.PurchasePrice = 30001m;
        });

        var rows = await RowsAsync(asset.Id);

        rows.Select(r => r.FiscalYear).Should().Equal(2026, 2027, 2028, 2029);
        rows[0].PeriodStart.Should().Be(new DateOnly(2026, 4, 1));
        rows[0].PeriodEnd.Should().Be(new DateOnly(2026, 9, 30));
        rows[0].Amount.Should().Be(5013.70m);
        rows[1].AccumulatedEnd.Should().Be(15013.70m);
        rows[3].Amount.Should().Be(4986.30m);
        rows[3].BookValueEnd.Should().Be(1m);
        rows.Should().OnlyContain(r => r.BookValueEnd >= 1m);
    }

    [Fact]
    public async Task A_purchase_in_october_or_later_belongs_to_the_next_fiscal_year()
    {
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.PurchaseDate = new DateOnly(2025, 12, 31);
            a.PurchasePrice = 3001m;
        });

        (await RowsAsync(asset.Id))[0].FiscalYear.Should().Be(2026);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0.5, true)]
    [InlineData(5000, false)]
    public async Task No_row_for_an_asset_priced_at_one_baht_or_less_or_without_a_purchase_date(double price, bool hasDate)
    {
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.PurchaseDate = hasDate ? new DateOnly(2025, 10, 1) : null;
            a.PurchasePrice = (decimal)price;
        });

        (await RowsAsync(asset.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task Depreciation_stops_on_the_day_of_disposal()
    {
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.PurchaseDate = new DateOnly(2025, 10, 1);
            a.PurchasePrice = 30001m;
        });
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        await factory.ExecuteAsync(async db =>
        {
            db.Disposals.Add(new Disposal
            {
                AssetId = asset.Id,
                Method = DisposalMethod.Destroy,
                Reason = "ชำรุด",
                ApprovalDocNo = "A-1",
                DisposedAt = new DateOnly(2027, 3, 31),
                PerformedBy = staff.Id,
            });
            await db.SaveChangesAsync();
        });

        var rows = await RowsAsync(asset.Id);

        rows.Select(r => r.FiscalYear).Should().Equal(2026, 2027);
        rows[1].PeriodEnd.Should().Be(new DateOnly(2027, 3, 31));
        // 2026-10-01 .. 2027-03-31 is 182 of 365 days.
        rows[1].Amount.Should().Be(4986.30m);
    }
}
