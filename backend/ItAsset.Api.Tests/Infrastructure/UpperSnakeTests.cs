using ItAsset.Api.Infrastructure.Http;

namespace ItAsset.Api.Tests.Infrastructure;

public class UpperSnakeTests
{
    public enum Sample { InUse, LoginFailed }

    [Fact]
    public void Name_converts_pascal_case_to_upper_snake()
    {
        UpperSnake.Name(Sample.InUse).Should().Be("IN_USE");
        UpperSnake.Name(Sample.LoginFailed).Should().Be("LOGIN_FAILED");
    }

    [Theory]
    [InlineData("IN_USE", Sample.InUse)]
    [InlineData("login_failed", Sample.LoginFailed)]
    public void TryParse_accepts_upper_snake_ignoring_case(string input, Sample expected)
    {
        UpperSnake.TryParse<Sample>(input, out var value).Should().BeTrue();
        value.Should().Be(expected);
    }

    [Theory]
    [InlineData("InUse")]
    [InlineData("0")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("BROKEN")]
    public void TryParse_rejects_anything_else(string? input)
    {
        UpperSnake.TryParse<Sample>(input, out _).Should().BeFalse();
    }
}
