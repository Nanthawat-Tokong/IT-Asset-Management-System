using System.Text.RegularExpressions;

namespace ItAsset.Api.Infrastructure.Text;

public static partial class TextNormalize
{
    /// <summary>Trims the text; blank text becomes null so optional columns stay empty.</summary>
    public static string? TrimToNull(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>Trims the text and turns every run of whitespace into one space.</summary>
    public static string CollapseSpaces(string text) => Whitespace().Replace(text.Trim(), " ");

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
