using ItAsset.Api.Infrastructure.Http;

namespace ItAsset.Api.Tests.Infrastructure;

public class PageQueryTests
{
    [Fact]
    public void Zero_values_fall_back_to_defaults()
    {
        var q = new PageQuery { Page = 0, PageSize = 0 };

        q.SafePage.Should().Be(1);
        q.SafePageSize.Should().Be(20);
    }

    [Fact]
    public void Huge_page_size_is_clamped_to_500()
    {
        var q = new PageQuery { Page = 3, PageSize = 10000 };

        q.SafePage.Should().Be(3);
        q.SafePageSize.Should().Be(500);
    }

    [Fact]
    public void Missing_values_use_defaults()
    {
        var q = new PageQuery();

        q.SafePage.Should().Be(1);
        q.SafePageSize.Should().Be(20);
    }

    [Fact]
    public void Absurd_page_is_capped_so_the_sql_offset_cannot_overflow()
    {
        var q = new PageQuery { Page = int.MaxValue, PageSize = 500 };

        q.SafePage.Should().Be(1_000_000);
        ((long)(q.SafePage - 1) * q.SafePageSize).Should().BeLessThan(int.MaxValue);
    }

    [Fact]
    public void Negative_page_becomes_first_page()
    {
        new PageQuery { Page = -4, PageSize = 7 }.SafePage.Should().Be(1);
        new PageQuery { Page = -4, PageSize = 7 }.SafePageSize.Should().Be(7);
    }
}
