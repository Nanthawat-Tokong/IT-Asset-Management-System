using System.Text.RegularExpressions;

namespace ItAsset.Api.Modules.Assets.Qr;

/// <summary>
/// Finds license keys written in free text, so they are encrypted or masked instead of being stored,
/// audited or shown. A key printed without a label cannot be told apart from other text unless it is known.
/// </summary>
public static partial class LicenseKeyText
{
    public const string Mask = "***";

    // Masking a shorter value would also hit ordinary words.
    private const int MinimumKnownKeyLength = 6;

    private const string Label =
        @"(?:licen[cs]e(?:[ \t]*(?:key|no\.?|number|code))?|product[ \t]*key|activation[ \t]*(?:key|code)|serial[ \t]*key|cd[ \t]*key"
        + "|ไลเซนส์|ไลเซ้นส์|ลิขสิทธิ์|คีย์ผลิตภัณฑ์|คีย์|รหัสไลเซนส์|รหัสไลเซ้นส์|รหัสลิขสิทธิ์)";

    public static bool IsLicenseLabel(string label) => WholeLabel().IsMatch(label);

    /// <summary>The first labelled key in the text, or null.</summary>
    public static string? Extract(string? text)
    {
        var value = text is null ? null : LicenseLine().Match(text).Groups["value"].Value.Trim();
        return string.IsNullOrEmpty(value) || value == Mask ? null : value;
    }

    /// <summary>Masks every labelled key, and <paramref name="knownKey"/> wherever it appears.</summary>
    public static string? Redact(string? text, string? knownKey = null)
    {
        if (text is null)
        {
            return null;
        }

        var redacted = LicenseLine().Replace(text, match => match.Groups["label"].Value + Mask);
        return knownKey is { Length: >= MinimumKnownKeyLength }
            ? redacted.Replace(knownKey, Mask, StringComparison.OrdinalIgnoreCase)
            : redacted;
    }

    [GeneratedRegex(
        $@"^(?<label>[ \t]*{Label}[ \t]*(?:[:：=][ \t]*|(?<=key)[ \t]+))(?<value>[^\r\n]*[^\s])",
        RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LicenseLine();

    [GeneratedRegex($@"^\s*{Label}\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WholeLabel();
}
