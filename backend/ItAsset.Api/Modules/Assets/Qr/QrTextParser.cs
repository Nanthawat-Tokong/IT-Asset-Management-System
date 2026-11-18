using System.Text.RegularExpressions;
using ItAsset.Api.Infrastructure.Text;

namespace ItAsset.Api.Modules.Assets.Qr;

/// <summary>Reads "label : value" stickers from vendors. To support a new sticker, add its labels here.</summary>
public static partial class QrTextParser
{
    private static readonly HashSet<string> SerialLabels = Labels("หมายเลขเครื่อง", "S/N", "SN", "Serial", "Serial No", "Serial Number");
    private static readonly HashSet<string> BrandModelLabels = Labels("ผลิตภัณฑ์ยี่ห้อ/รุ่น", "ยี่ห้อ/รุ่น", "Brand/Model");
    private static readonly HashSet<string> BrandLabels = Labels("ยี่ห้อ", "Brand");
    private static readonly HashSet<string> ModelLabels = Labels("รุ่น", "Model");
    private static readonly HashSet<string> ContractLabels = Labels("สัญญาบริการ", "สัญญาเลขที่", "เลขที่สัญญา", "Contract", "Contract No");
    private static readonly HashSet<string> DepartmentLabels = Labels("ฝ่ายงาน/สาขา", "ฝ่ายงาน", "หน่วยงาน", "Department");

    public static QrParseResult Parse(string text)
    {
        var lines = NormalizeLines(text);

        var systemCode = SystemAssetCode().Match(string.Join('\n', lines));
        if (systemCode.Success)
        {
            return new QrParseResult(SystemAssetCode: systemCode.Groups["code"].Value);
        }

        var result = new QrParseResult();
        List<string> extras = [];

        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            var colon = line.IndexOf(':');
            if (colon < 0 || UrlScheme().IsMatch(line))
            {
                result = ReadVendorLine(result, line);
                continue;
            }

            var label = TextNormalize.CollapseSpaces(line[..colon]).TrimEnd('.');
            var value = line[(colon + 1)..].Trim();

            if (IsServiceDeskLabel(label))
            {
                // Some stickers put the number on the line after the label.
                if (value.Length == 0 && index + 1 < lines.Count && !lines[index + 1].Contains(':'))
                {
                    value = lines[++index];
                }

                result = result with { ServiceDeskPhone = result.ServiceDeskPhone ?? NullIfEmpty(value) };
            }
            else if (value.Length > 0)
            {
                result = ReadLabel(result, label, value, extras);
            }
        }

        return result with
        {
            SpecExtras = extras.Count > 0 ? string.Join('\n', extras) : null,
            HasLicenseKey = LicenseKeyText.Extract(string.Join('\n', lines)) is not null,
        };
    }

    private static QrParseResult ReadLabel(QrParseResult result, string label, string value, List<string> extras)
    {
        // The key itself never leaves through the parse result.
        if (LicenseKeyText.IsLicenseLabel(label))
        {
            return result;
        }

        if (SerialLabels.Contains(label))
        {
            return result with { SerialNumber = result.SerialNumber ?? value.ToUpperInvariant() };
        }

        if (BrandModelLabels.Contains(label))
        {
            var parts = value.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return result with
            {
                Brand = result.Brand ?? parts[0],
                Model = result.Model ?? (parts.Length > 1 ? parts[1] : null),
            };
        }

        if (BrandLabels.Contains(label))
        {
            return result with { Brand = result.Brand ?? value };
        }

        if (ModelLabels.Contains(label))
        {
            return result with { Model = result.Model ?? value };
        }

        if (ContractLabels.Contains(label))
        {
            return result with { ContractNo = result.ContractNo ?? TextNormalize.CollapseSpaces(value) };
        }

        if (DepartmentLabels.Contains(label))
        {
            return result with { DepartmentName = result.DepartmentName ?? value };
        }

        if (label.Contains("ประกัน", StringComparison.Ordinal) || label.Contains("warranty", StringComparison.OrdinalIgnoreCase))
        {
            return ReadWarranty(result, label, value);
        }

        extras.Add($"{label}: {value}");
        return result;
    }

    /// <summary>Reads a period or one labelled date. Anything else is reported so staff can check it.</summary>
    private static QrParseResult ReadWarranty(QrParseResult result, string label, string value)
    {
        var (start, end) = ThaiDateParser.ParseRange(value);
        if (start is null && ThaiDateParser.ParseDate(value) is { } date)
        {
            var wording = $"{label} {value}";
            var saysEnd = WarrantyEndWord().IsMatch(wording);
            var saysStart = WarrantyStartWord().IsMatch(wording);
            start = saysStart && !saysEnd ? date : null;
            end = saysEnd && !saysStart ? date : null;
        }

        return start is null && end is null
            ? result with { UnreadWarranty = result.UnreadWarranty ?? value }
            : result with { WarrantyStart = result.WarrantyStart ?? start, WarrantyEnd = result.WarrantyEnd ?? end };
    }

    private static QrParseResult ReadVendorLine(QrParseResult result, string line)
    {
        var isVendor = result.VendorName is null
            && (line.StartsWith("บริษัท", StringComparison.Ordinal)
                || line.Contains("จำกัด", StringComparison.Ordinal)
                || line.Contains("Co., Ltd", StringComparison.OrdinalIgnoreCase)
                || line.Contains("Co.,Ltd", StringComparison.OrdinalIgnoreCase));
        if (!isVendor)
        {
            return result;
        }

        var withCode = VendorWithCode().Match(line);
        return withCode.Success
            ? result with { VendorName = withCode.Groups["name"].Value, VendorCode = withCode.Groups["code"].Value }
            : result with { VendorName = line };
    }

    private static bool IsServiceDeskLabel(string label) =>
        label.Contains("โทร", StringComparison.Ordinal) || ServiceDeskWord().IsMatch(label);

    private static List<string> NormalizeLines(string text) =>
        text.Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Replace('：', ':')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

    private static string? NullIfEmpty(string value) => value.Length > 0 ? value : null;

    private static HashSet<string> Labels(params string[] labels) => new(labels, StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"^(?:https?://\S+/a/)?(?<code>IT-[0-9]{6})/?$")]
    private static partial Regex SystemAssetCode();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.-]*://")]
    private static partial Regex UrlScheme();

    // Whole words only: "Tel" must not match "Intel" or "Hotel".
    [GeneratedRegex(@"\b(?:service\s*desk|tel)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ServiceDeskWord();

    [GeneratedRegex(@"^(?<name>.+?)\s*\((?<code>[A-Za-z0-9-]+)\)$")]
    private static partial Regex VendorWithCode();

    [GeneratedRegex(@"หมด|สิ้นสุด|ครบกำหนด|ถึง|\b(?:end|ends|expires?|expiry|until)\b", RegexOptions.IgnoreCase)]
    private static partial Regex WarrantyEndWord();

    [GeneratedRegex(@"เริ่ม|\b(?:start|starts|from)\b", RegexOptions.IgnoreCase)]
    private static partial Regex WarrantyStartWord();
}
