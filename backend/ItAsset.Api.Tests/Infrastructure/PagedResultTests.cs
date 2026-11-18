using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ItAsset.Api.Tests.Infrastructure;

[Collection(ApiCollection.Name)]
public class PagedResultTests(ApiFactory factory)
{
    [Fact]
    public async Task Returns_the_requested_page_and_the_full_total()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var numbers = db.Database.SqlQuery<int>($"""SELECT generate_series(1, 5) AS "Value" """).OrderBy(n => n);

        var result = await numbers.ToPagedResultAsync(new PageQuery { Page = 2, PageSize = 2 }, CancellationToken.None);

        result.Items.Should().Equal(3, 4);
        result.Page.Should().Be(2);
        result.PageSize.Should().Be(2);
        result.Total.Should().Be(5);
    }
}
