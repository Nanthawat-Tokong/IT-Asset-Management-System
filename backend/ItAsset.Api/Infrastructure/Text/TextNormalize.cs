namespace ItAsset.Api.Infrastructure.Text;

public static class TextNormalize
{
    /// <summary>Trims the text; blank text becomes null so optional columns stay empty.</summary>
    public static string? TrimToNull(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
