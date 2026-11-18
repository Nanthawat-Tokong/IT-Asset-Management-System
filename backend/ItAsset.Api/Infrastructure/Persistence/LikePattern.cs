namespace ItAsset.Api.Infrastructure.Persistence;

public static class LikePattern
{
    /// <summary>An ILIKE "contains" pattern in which %, _ and \ in the search text are ordinary characters.</summary>
    public static string Contains(string text)
    {
        var escaped = text.Trim()
            .Replace(@"\", @"\\")
            .Replace("%", @"\%")
            .Replace("_", @"\_");
        return $"%{escaped}%";
    }
}
