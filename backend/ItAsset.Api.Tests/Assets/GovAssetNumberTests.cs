using ItAsset.Api.Modules.Assets;

namespace ItAsset.Api.Tests.Assets;

public class GovAssetNumberTests
{
    [Theory]
    [InlineData(2025, 9, 30, 2568)]
    [InlineData(2025, 10, 1, 2569)]
    [InlineData(2026, 1, 15, 2569)]
    public void Fiscal_year_starts_on_1_October(int year, int month, int day, int expected)
    {
        GovAssetNumber.FiscalYearBe(new DateOnly(year, month, day)).Should().Be(expected);
    }

    [Theory]
    [InlineData(1, 2568, "7440-001-0001/68")]
    [InlineData(12345, 2600, "7440-001-12345/00")]
    public void Format_uses_four_digit_running_number_and_two_digit_year(int running, int year, string expected)
    {
        GovAssetNumber.Format("7440-001", running, year).Should().Be(expected);
    }

    [Fact]
    public void TryParseRunning_reads_the_running_number()
    {
        GovAssetNumber.TryParseRunning("7440-001-0007/68", "7440-001", 2568, out var running).Should().BeTrue();
        running.Should().Be(7);
    }

    [Theory]
    [InlineData("7440-002-0007/68")]
    [InlineData("7440-001-0007/69")]
    [InlineData("7440-001-ABCD/68")]
    [InlineData("7440-001-/68")]
    public void TryParseRunning_rejects_other_prefixes_years_and_shapes(string value)
    {
        GovAssetNumber.TryParseRunning(value, "7440-001", 2568, out _).Should().BeFalse();
    }
}
