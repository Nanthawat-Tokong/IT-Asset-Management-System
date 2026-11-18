using System.Globalization;

namespace ItAsset.Api.Modules.Assets;

public sealed record GovAssetNoProposal(string? Proposal);

/// <summary>Government asset numbers: {prefix}-{running}/{last two digits of the Buddhist fiscal year}.</summary>
public static class GovAssetNumber
{
    private const int BuddhistEraOffset = 543;
    private const int FiscalYearStartMonth = 10;

    /// <summary>The Thai fiscal year runs 1 Oct - 30 Sep and is named after the year it ends in.</summary>
    public static int FiscalYearBe(DateOnly date) =>
        date.Year + BuddhistEraOffset + (date.Month >= FiscalYearStartMonth ? 1 : 0);

    public static string Format(string prefix, int running, int fiscalYearBe) =>
        string.Create(CultureInfo.InvariantCulture, $"{prefix}-{running:D4}{YearSuffix(fiscalYearBe)}");

    public static string LikePattern(string prefix, int fiscalYearBe) => $"{prefix}-%{YearSuffix(fiscalYearBe)}";

    public static bool TryParseRunning(string govAssetNo, string prefix, int fiscalYearBe, out int running)
    {
        running = 0;
        var start = $"{prefix}-";
        var end = YearSuffix(fiscalYearBe);
        if (govAssetNo.Length <= start.Length + end.Length
            || !govAssetNo.StartsWith(start, StringComparison.Ordinal)
            || !govAssetNo.EndsWith(end, StringComparison.Ordinal))
        {
            return false;
        }

        var digits = govAssetNo[start.Length..^end.Length];
        return digits.All(char.IsAsciiDigit)
            && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out running);
    }

    private static string YearSuffix(int fiscalYearBe) =>
        string.Create(CultureInfo.InvariantCulture, $"/{fiscalYearBe % 100:D2}");
}
