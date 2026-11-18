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
    public void ParseDate_reads_thai_and_english_dates(string text, int year, int month, int day)
    {
        ThaiDateParser.ParseDate(text).Should().Be(new DateOnly(year, month, day));
    }

    [Theory]
    [InlineData("31 กุมภาพันธ์ 2568")]
    [InlineData("31/02/2568")]
    [InlineData("abc")]
    [InlineData("")]
    public void ParseDate_returns_null_for_impossible_or_unreadable_dates(string text)
    {
        ThaiDateParser.ParseDate(text).Should().BeNull();
    }

    [Theory]
    [InlineData("1 เมษายน 2568 ถึง 31 มีนาคม 2571")]
    [InlineData("01/04/2568 - 31/03/2571")]
    [InlineData("01/04/2568 – 31/03/2571")]
    [InlineData("1 April 2025 to 31 March 2028")]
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
