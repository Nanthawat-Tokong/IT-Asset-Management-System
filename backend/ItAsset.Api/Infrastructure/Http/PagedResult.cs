using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Infrastructure.Http;

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

public static class PagedResultExtensions
{
    /// <summary>Runs the count and the page query. The query must already be ordered.</summary>
    public static async Task<PagedResult<T>> ToPagedResultAsync<T>(this IQueryable<T> query, PageQuery page, CancellationToken ct)
    {
        var total = await query.CountAsync(ct);
        var items = await query
            .Skip((page.SafePage - 1) * page.SafePageSize)
            .Take(page.SafePageSize)
            .ToListAsync(ct);

        return new PagedResult<T>(items, page.SafePage, page.SafePageSize, total);
    }
}
