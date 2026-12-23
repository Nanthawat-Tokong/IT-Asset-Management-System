using System.Globalization;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets;

namespace ItAsset.Api.Modules.Reports;

public enum ReportParamKind
{
    Guid,
    Date,
    Int,
    AssetStatus,
    GuidList,
}

public sealed record ReportParam(string Name, ReportParamKind Kind, bool Required = false, int Min = 0, int Max = 0, int? Default = null);

public sealed record ReportDefinition(string Key, string Title, bool PdfOnly, IReadOnlyList<ReportParam> Params);

/// <summary>What each report accepts. The API validates everything here; report-service only ever sees checked values.</summary>
public static class ReportDefinitions
{
    public const int MaxLabelAssets = 200;

    public static readonly IReadOnlyList<ReportDefinition> All =
    [
        new("asset-register", "ทะเบียนทรัพย์สิน", false,
            [new("categoryId", ReportParamKind.Guid), new("locationId", ReportParamKind.Guid), new("departmentId", ReportParamKind.Guid), new("status", ReportParamKind.AssetStatus)]),
        new("asset-ledger", "ทะเบียนคุมครุภัณฑ์รายชิ้น", false, [new("assetId", ReportParamKind.Guid, Required: true)]),
        new("depreciation-summary", "สรุปค่าเสื่อมราคาประจำปีงบประมาณ", false,
            [new("fiscalYear", ReportParamKind.Int, Required: true, Min: 2000, Max: 2200), new("categoryId", ReportParamKind.Guid)]),
        new("expiring", "ใกล้หมดประกัน/ไลเซนส์", false, [new("days", ReportParamKind.Int, Min: 1, Max: 3650, Default: 30)]),
        new("repair-history", "ประวัติซ่อมและค่าใช้จ่าย", false,
            [new("fromDate", ReportParamKind.Date), new("toDate", ReportParamKind.Date), new("categoryId", ReportParamKind.Guid)]),
        new("disposals", "ทรัพย์สินที่จำหน่าย", false, [new("fromDate", ReportParamKind.Date), new("toDate", ReportParamKind.Date)]),
        new("stock-count-result", "ผลการตรวจนับทรัพย์สิน", false, [new("stockCountId", ReportParamKind.Guid, Required: true)]),
        new("qr-labels", "ฉลาก QR", true, [new("assetIds", ReportParamKind.GuidList, Required: true, Max: MaxLabelAssets)]),
        // One 50 x 30 mm label per page, for a label printer (USB or Bluetooth).
        new("qr-label-roll", "ฉลาก QR แบบม้วน 50×30 มม.", true, [new("assetIds", ReportParamKind.GuidList, Required: true, Max: MaxLabelAssets)]),
    ];

    public static ReportDefinition? Find(string key) => All.FirstOrDefault(r => r.Key == key);

    /// <summary>Checks and normalises the query values. Returns only the parameters that were given (or defaulted).</summary>
    public static Dictionary<string, string> Validate(ReportDefinition report, IReadOnlyDictionary<string, string?> query)
    {
        var result = new Dictionary<string, string>();
        foreach (var p in report.Params)
        {
            var raw = query.GetValueOrDefault(p.Name)?.Trim();
            if (string.IsNullOrEmpty(raw))
            {
                if (p.Default is { } d)
                {
                    result[p.Name] = d.ToString(CultureInfo.InvariantCulture);
                }
                else if (p.Required)
                {
                    throw new ValidationFailedException(p.Name, Messages.ReportParamRequired);
                }

                continue;
            }

            result[p.Name] = Normalise(p, raw);
        }

        if (result.TryGetValue("fromDate", out var from) && result.TryGetValue("toDate", out var to)
            && string.CompareOrdinal(from, to) > 0)
        {
            throw new ValidationFailedException("toDate", Messages.ReportDateRange);
        }

        return result;
    }

    private static string Normalise(ReportParam p, string raw)
    {
        switch (p.Kind)
        {
            case ReportParamKind.Guid when Guid.TryParse(raw, out var id):
                return id.ToString();
            case ReportParamKind.Date when DateOnly.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date):
                return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            case ReportParamKind.Int when int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= p.Min && n <= p.Max:
                return n.ToString(CultureInfo.InvariantCulture);
            case ReportParamKind.AssetStatus when UpperSnake.TryParse<AssetStatus>(raw, out var status):
                return UpperSnake.Name(status);
            case ReportParamKind.GuidList:
                var parts = raw.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                var ids = parts.Select(x => Guid.TryParse(x, out var g) ? g : (Guid?)null).ToList();
                if (parts.Length > 0 && parts.Length <= p.Max && ids.All(g => g is not null))
                {
                    return string.Join(',', ids.Select(g => g!.Value.ToString()).Distinct());
                }

                break;
        }

        throw new ValidationFailedException(p.Name, Messages.ReportParamInvalid);
    }
}
