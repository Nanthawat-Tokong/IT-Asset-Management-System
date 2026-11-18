namespace ItAsset.Api.Infrastructure.Http;

/// <summary>Paging query string (?page=&amp;pageSize=). Bound with [AsParameters]; use the Safe* values.</summary>
public sealed class PageQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 500;
    /// <summary>Keeps (page - 1) * pageSize inside int range for the SQL OFFSET.</summary>
    public const int MaxPage = 1_000_000;

    public int? Page { get; set; }
    public int? PageSize { get; set; }

    public int SafePage => Page switch
    {
        null or < 1 => 1,
        > MaxPage => MaxPage,
        var p => p.Value,
    };

    public int SafePageSize => PageSize switch
    {
        null or < 1 => DefaultPageSize,
        > MaxPageSize => MaxPageSize,
        var s => s.Value,
    };
}
