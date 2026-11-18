using System.Globalization;
using System.Text.RegularExpressions;

namespace ItAsset.Api.Modules.Assets.Qr;

/// <summary>Finds the dates printed on vendor stickers. Buddhist years become Christian years.</summary>
public static partial class ThaiDateParser
{
    private const int BuddhistEraOffset = 543;
    private const int FirstBuddhistYear = 2400;

    // Stickers print 68 for 2568, while a short year below 50 can only sensibly mean 20xx.
    private const int FirstShortBuddhistYear = 50;
    private const int BuddhistCentury = 2500;
    private const int ChristianCentury = 2000;

    private static readonly Dictionary<string, int> Months = BuildMonths();

    /// <summary>The date in the text, or null unless it holds exactly one readable date.</summary>
    public static DateOnly? ParseDate(string text)
    {
        var dates = FindDates(text);
        return dates.Count == 1 ? dates[0] : null;
    }

    /// <summary>Both ends of a period, or nothing unless the text holds exactly two readable dates.</summary>
    public static (DateOnly? Start, DateOnly? End) ParseRange(string text)
    {
        var dates = FindDates(text);
        return dates.Count == 2 ? (dates[0], dates[1]) : (null, null);
    }

    private static List<DateOnly> FindDates(string text)
    {
        var dates = new List<DateOnly>();
        foreach (Match match in DateToken().Matches(EraMarker().Replace(ToLatinDigits(text), " ")))
        {
            if (ToDate(match) is not { } date)
            {
                return [];
            }

            dates.Add(date);
        }

        return dates;
    }

    private static DateOnly? ToDate(Match match)
    {
        var monthName = match.Groups["monthName"];
        var month = monthName.Success ? Months.GetValueOrDefault(MonthKey(monthName.Value)) : Number(match, "month");
        return Create(FullYear(match.Groups["year"].Value), month, Number(match, "day"));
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

    private static int FullYear(string digits)
    {
        var year = int.Parse(digits, CultureInfo.InvariantCulture);
        if (digits.Length > 2)
        {
            return year;
        }

        return year >= FirstShortBuddhistYear ? BuddhistCentury + year : ChristianCentury + year;
    }

    private static int Number(Match match, string group) =>
        int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);

    private static string ToLatinDigits(string text) =>
        string.Concat(text.Select(c => c is >= '๐' and <= '๙' ? (char)('0' + (c - '๐')) : c));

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

    // In order: 2025-04-01, then 1/4/2568 (also with - or .), then 1 เม.ย. 2568.
    [GeneratedRegex(
        @"(?<![0-9])
          (?:
              (?<year>[0-9]{4}) - (?<month>[0-9]{1,2}) - (?<day>[0-9]{1,2})
            | (?<day>[0-9]{1,2}) [/.-] (?<month>[0-9]{1,2}) [/.-] (?<year>[0-9]{4}|[0-9]{2})
            | (?<day>[0-9]{1,2}) \s* (?<monthName>\p{L}[\p{L}\p{M}]*(?:\.\s?[\p{L}\p{M}]+)*\.?) \s* (?<year>[0-9]{4}|[0-9]{2})
          )
          (?![0-9])",
        RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex DateToken();

    [GeneratedRegex(@"พ\.?\s?ศ\.?|ค\.?\s?ศ\.?|\b(?:B\.?E\.?|A\.?D\.?)(?=\s|[0-9]|$)", RegexOptions.IgnoreCase)]
    private static partial Regex EraMarker();
}
