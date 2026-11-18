using System.Globalization;
using System.Text.RegularExpressions;

namespace ItAsset.Api.Modules.Assets.Qr;

/// <summary>Reads the dates printed on vendor stickers. Buddhist years become Christian years.</summary>
public static partial class ThaiDateParser
{
    private const int BuddhistEraOffset = 543;
    private const int FirstBuddhistYear = 2400;

    private static readonly Dictionary<string, int> Months = BuildMonths();

    public static DateOnly? ParseDate(string text)
    {
        var value = text.Trim();

        var numeric = NumericDate().Match(value);
        if (numeric.Success)
        {
            return Create(Number(numeric, "year"), Number(numeric, "month"), Number(numeric, "day"));
        }

        var named = NamedDate().Match(value);
        return named.Success && Months.TryGetValue(MonthKey(named.Groups["month"].Value), out var month)
            ? Create(Number(named, "year"), month, Number(named, "day"))
            : null;
    }

    public static (DateOnly? Start, DateOnly? End) ParseRange(string text)
    {
        var parts = RangeSeparator().Split(text.Trim(), 2);
        return parts.Length == 2 ? (ParseDate(parts[0]), ParseDate(parts[1])) : (null, null);
    }

    private static DateOnly? Create(int year, int month, int day)
    {
        var christianYear = year >= FirstBuddhistYear ? year - BuddhistEraOffset : year;
        var isValid = christianYear is >= 1 and <= 9999
            && month is >= 1 and <= 12
            && day >= 1
            && day <= DateTime.DaysInMonth(christianYear, month);
        return isValid ? new DateOnly(christianYear, month, day) : null;
    }

    private static int Number(Match match, string group) =>
        int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);

    private static string MonthKey(string month) =>
        month.Replace(".", "").Replace(" ", "").ToLowerInvariant();

    private static Dictionary<string, int> BuildMonths()
    {
        string[][] names =
        [
            ["มกราคม", "มค", "january", "jan"],
            ["กุมภาพันธ์", "กพ", "february", "feb"],
            ["มีนาคม", "มีค", "march", "mar"],
            ["เมษายน", "เมย", "april", "apr"],
            ["พฤษภาคม", "พค", "may"],
            ["มิถุนายน", "มิย", "june", "jun"],
            ["กรกฎาคม", "กค", "july", "jul"],
            ["สิงหาคม", "สค", "august", "aug"],
            ["กันยายน", "กย", "september", "sep", "sept"],
            ["ตุลาคม", "ตค", "october", "oct"],
            ["พฤศจิกายน", "พย", "november", "nov"],
            ["ธันวาคม", "ธค", "december", "dec"],
        ];

        var months = new Dictionary<string, int>();
        for (var index = 0; index < names.Length; index++)
        {
            foreach (var name in names[index])
            {
                months[name] = index + 1;
            }
        }

        return months;
    }

    [GeneratedRegex("^(?<day>[0-9]{1,2})/(?<month>[0-9]{1,2})/(?<year>[0-9]{4})$")]
    private static partial Regex NumericDate();

    [GeneratedRegex(@"^(?<day>[0-9]{1,2})\s*(?<month>[^0-9]+?)\s*(?<year>[0-9]{4})$")]
    private static partial Regex NamedDate();

    [GeneratedRegex(@"\s+(?:ถึง|-|–|to)\s+", RegexOptions.IgnoreCase)]
    private static partial Regex RangeSeparator();
}
