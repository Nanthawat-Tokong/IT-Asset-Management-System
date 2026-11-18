using ItAsset.Api.Modules.Assets.Qr;

namespace ItAsset.Api.Tests.Assets.Qr;

public class ThaiDateParserTests
{
    [Theory]
    [InlineData("1 เมษายน 2568", 2025, 4, 1)]
    [InlineData("31 มี.ค. 2571", 2028, 3, 31)]
    [InlineData("1 เม.ย 2568", 2025, 4, 1)]
    [InlineData("1 เมย 2568", 2025, 4, 1)]
    [InlineData("01/04/2568", 2025, 4, 1)]
    [InlineData("01/04/2025", 2025, 4, 1)]
    [InlineData("1 April 2025", 2025, 4, 1)]
    [InlineData("1 Apr 2025", 2025, 4, 1)]
    [InlineData("1 เมษายน พ.ศ. 2568", 2025, 4, 1)]
    [InlineData("1 เมษายน พ.ศ.2568", 2025, 4, 1)]
    [InlineData("1 เมษายน พศ 2568", 2025, 4, 1)]
    [InlineData("1 เม.ย. 68", 2025, 4, 1)]
    [InlineData("31 มี.ค. 71", 2028, 3, 31)]
    [InlineData("๑ เมษายน ๒๕๖๘", 2025, 4, 1)]
    [InlineData("๐๑/๐๔/๒๕๖๘", 2025, 4, 1)]
    [InlineData("1/4/68", 2025, 4, 1)]
    [InlineData("1/4/25", 2025, 4, 1)]
    [InlineData("1-4-2568", 2025, 4, 1)]
    [InlineData("2025-04-01", 2025, 4, 1)]
    [InlineData("2568-04-01", 2025, 4, 1)]
    [InlineData("ถึงวันที่ 31 มีนาคม 2571", 2028, 3, 31)]
    public void ParseDate_reads_thai_and_english_dates(string text, int year, int month, int day)
    {
        ThaiDateParser.ParseDate(text).Should().Be(new DateOnly(year, month, day));
    }

    [Theory]
    [InlineData("31 กุมภาพันธ์ 2568")]
    [InlineData("31/02/2568")]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("3 ปี")]
    [InlineData("1 เมษายน 2568 ถึง 31 มีนาคม 2571")]
    public void ParseDate_returns_null_for_impossible_or_unreadable_dates(string text)
    {
        ThaiDateParser.ParseDate(text).Should().BeNull();
    }

    [Theory]
    [InlineData("1 เมษายน 2568 ถึง 31 มีนาคม 2571")]
    [InlineData("01/04/2568 - 31/03/2571")]
    [InlineData("01/04/2568 – 31/03/2571")]
    [InlineData("1 April 2025 to 31 March 2028")]
    [InlineData("1 เมษายน พ.ศ. 2568 ถึง 31 มีนาคม พ.ศ. 2571")]
    [InlineData("1 เม.ย. 68 ถึง 31 มี.ค. 71")]
    [InlineData("๑/๔/๒๕๖๘ - ๓๑/๓/๒๕๗๑")]
    [InlineData("2025-04-01 - 2028-03-31")]
    [InlineData("2025-04-01 ถึง 2028-03-31")]
    [InlineData("1/4/2568-31/3/2571")]
    [InlineData("1/4/2568ถึง31/3/2571")]
    [InlineData("วันที่ 1 เมษายน 2568 ถึงวันที่ 31 มีนาคม 2571")]
    [InlineData("1 เมษายน 2568 จนถึง 31 มีนาคม 2571")]
    public void ParseRange_splits_on_supported_separators(string text)
    {
        ThaiDateParser.ParseRange(text).Should().Be((new DateOnly(2025, 4, 1), new DateOnly(2028, 3, 31)));
    }

    [Fact]
    public void ParseRange_without_separator_returns_nothing()
    {
        ThaiDateParser.ParseRange("1 เมษายน 2568").Should().Be(((DateOnly?)null, (DateOnly?)null));
    }
}
