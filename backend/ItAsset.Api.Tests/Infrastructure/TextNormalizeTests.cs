using ItAsset.Api.Infrastructure.Text;

namespace ItAsset.Api.Tests.Infrastructure;

public class TextNormalizeTests
{
    [Theory]
    [InlineData("  จพ.(สบส.)   038/2568 ", "จพ.(สบส.) 038/2568")]
    [InlineData("a\t\nb", "a b")]
    [InlineData("   ", "")]
    public void CollapseSpaces_trims_and_joins_whitespace(string input, string expected)
    {
        TextNormalize.CollapseSpaces(input).Should().Be(expected);
    }

    [Theory]
    [InlineData(" a ", "a")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void TrimToNull_turns_blank_text_into_null(string? input, string? expected)
    {
        TextNormalize.TrimToNull(input).Should().Be(expected);
    }
}
