using System.Globalization;
using ClosedXML.Excel;
using FluentValidation;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Text;
using ItAsset.Api.Modules.Assets.Qr;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Assets;

public sealed record AssetImportColumn(string Header, bool Required, string Hint);

/// <summary>One data row of the file. <see cref="Errors"/> is keyed by column header; empty when the row is fine.</summary>
public sealed record AssetImportRow(int Row, string? AssetCode, IReadOnlyDictionary<string, string[]> Errors);

public sealed record AssetImportResult(bool DryRun, int Total, int Imported, IReadOnlyList<AssetImportRow> Rows);

/// <summary>
/// Brings an existing asset register in from Excel. Every row goes through the same checks as the asset form
/// (<see cref="AssetsService.PrepareNewAsync"/>), and nothing is saved unless every row passes: a file is either
/// imported whole, in one transaction, or not at all. A trial run (and a refused file) uses no asset numbers.
/// </summary>
public sealed class AssetImportService(
    AppDbContext db, AssetsService assets, AssetCodeGenerator codes, IValidator<CreateAssetRequest> validator)
{
    public const int MaxRows = 2000;
    public const long MaxFileBytes = 5 * 1024 * 1024;

    /// <summary>
    /// An .xlsx is a zip file: a few kilobytes can unpack to gigabytes. A real import of
    /// <see cref="MaxRows"/> rows unpacks to a few megabytes.
    /// </summary>
    public const long MaxUnpackedBytes = 50 * 1024 * 1024;
    public const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private const string Category = "ประเภท";
    private const string Brand = "ยี่ห้อ";
    private const string Model = "รุ่น";
    private const string Spec = "รายละเอียด";
    private const string Serial = "Serial Number";
    private const string GovAssetNo = "เลขครุภัณฑ์";
    private const string PurchaseDate = "วันที่ซื้อ";
    private const string Price = "ราคา";
    private const string Vendor = "ผู้ขาย";
    private const string ContractNo = "เลขที่สัญญา";
    private const string WarrantyStart = "เริ่มประกัน";
    private const string WarrantyEnd = "สิ้นสุดประกัน";
    private const string LicenseKey = "License Key";
    private const string LicenseExpiry = "ไลเซนส์หมดอายุ";
    private const string Location = "สถานที่";
    private const string Department = "หน่วยงาน";
    private const string Holder = "ผู้ถือครอง";
    private const string Status = "สถานะ";
    private const string NextMaintenance = "บำรุงรักษาครั้งถัดไป";
    private const string Notes = "หมายเหตุ";
    private const string WholeRow = "แถวนี้";

    public static readonly IReadOnlyList<AssetImportColumn> Columns =
    [
        new(Category, true, "รหัสหรือชื่อประเภท ดูชีต รหัสที่ใช้ได้"),
        new(Brand, true, ""),
        new(Model, true, ""),
        new(Spec, false, ""),
        new(Serial, false, "ห้ามซ้ำ"),
        new(GovAssetNo, false, "ห้ามซ้ำ เช่น 7440-001-0001/68"),
        new(PurchaseDate, false, "เช่น 1/4/2568 หรือ 2025-04-01 หรือเซลล์วันที่"),
        new(Price, false, "ตัวเลข (บาท)"),
        new(Vendor, false, "รหัสหรือชื่อผู้ขาย"),
        new(ContractNo, false, "ต้องเป็นสัญญาของผู้ขายในแถวเดียวกัน"),
        new(WarrantyStart, false, "วันที่"),
        new(WarrantyEnd, false, "วันที่"),
        new(LicenseKey, false, "เก็บแบบเข้ารหัส"),
        new(LicenseExpiry, false, "วันที่"),
        new(Location, true, "รหัสหรือชื่อสถานที่"),
        new(Department, false, "รหัสหรือชื่อหน่วยงาน"),
        new(Holder, false, "ชื่อผู้ใช้ (เฉพาะสถานะ ใช้งาน)"),
        new(Status, true, "ใช้งาน หรือ สำรอง"),
        new(NextMaintenance, false, "วันที่"),
        new(Notes, false, ""),
    ];

    /// <summary>Validator and service field names, mapped back to the column the user typed them in.</summary>
    private static readonly Dictionary<string, string> FieldColumns = new(StringComparer.OrdinalIgnoreCase)
    {
        ["categoryId"] = Category, ["brand"] = Brand, ["model"] = Model, ["spec"] = Spec, ["serialNumber"] = Serial,
        ["govAssetNo"] = GovAssetNo, ["purchaseDate"] = PurchaseDate, ["purchasePrice"] = Price, ["vendorId"] = Vendor,
        ["contractId"] = ContractNo, ["warrantyStart"] = WarrantyStart, ["warrantyEnd"] = WarrantyEnd,
        ["licenseKey"] = LicenseKey, ["licenseExpiry"] = LicenseExpiry, ["locationId"] = Location,
        ["departmentId"] = Department, ["holderUserId"] = Holder, ["status"] = Status,
        ["nextMaintenanceDate"] = NextMaintenance, ["notes"] = Notes,
    };

    private static readonly Dictionary<string, AssetStatus> Statuses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ใช้งาน"] = AssetStatus.InUse, ["IN_USE"] = AssetStatus.InUse,
        ["สำรอง"] = AssetStatus.Spare, ["SPARE"] = AssetStatus.Spare,
        // Recognised so the form's own rule explains why they cannot be a starting status.
        ["ซ่อม"] = AssetStatus.Repair, ["REPAIR"] = AssetStatus.Repair,
        ["จำหน่าย"] = AssetStatus.Disposed, ["DISPOSED"] = AssetStatus.Disposed,
    };

    public async Task<byte[]> BuildTemplateAsync(CancellationToken ct)
    {
        var lookups = await LoadLookupsAsync(ct);
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("ทรัพย์สิน");
        for (var c = 0; c < Columns.Count; c++)
        {
            var cell = sheet.Cell(1, c + 1);
            cell.Value = Columns[c].Header + (Columns[c].Required ? " *" : "");
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = Columns[c].Required ? XLColor.LightYellow : XLColor.WhiteSmoke;
            if (Columns[c].Hint.Length > 0)
            {
                cell.CreateComment().AddText(Columns[c].Hint);
            }
        }

        sheet.SheetView.FreezeRows(1);
        sheet.Columns().Width = 18;

        var codesSheet = workbook.AddWorksheet("รหัสที่ใช้ได้");
        var lists = new (string Title, IEnumerable<(string Code, string Name)> Items)[]
        {
            (Category, lookups.Categories.Select(c => (c.Code, c.Name))),
            (Location, lookups.Locations.Select(l => (l.Code, l.Name))),
            (Department, lookups.Departments.Select(d => (d.Code, d.Name))),
            (Vendor, lookups.Vendors.Select(v => (v.VendorCode ?? "", v.Name))),
            (Status, new[] { ("ใช้งาน", "IN_USE"), ("สำรอง", "SPARE") }),
        };
        for (var i = 0; i < lists.Length; i++)
        {
            var column = i * 3 + 1;
            codesSheet.Cell(1, column).Value = lists[i].Title;
            codesSheet.Cell(1, column).Style.Font.Bold = true;
            var row = 2;
            foreach (var (code, name) in lists[i].Items)
            {
                codesSheet.Cell(row, column).Value = code;
                codesSheet.Cell(row, column + 1).Value = name;
                row++;
            }
        }

        codesSheet.Columns().AdjustToContents();
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public async Task<AssetImportResult> ImportAsync(Stream file, bool dryRun, CancellationToken ct)
    {
        using var workbook = OpenWorkbook(file);
        var sheet = workbook.Worksheets.First();
        var columnOf = ReadHeader(sheet);
        var dataRows = DataRows(sheet, columnOf).ToList();
        if (dataRows.Count == 0)
        {
            throw new ValidationFailedException("file", "ไม่พบข้อมูลในไฟล์ (แถวแรกต้องเป็นหัวคอลัมน์ ข้อมูลเริ่มแถวที่ 2)");
        }

        if (dataRows.Count > MaxRows)
        {
            throw new ValidationFailedException("file", $"นำเข้าได้ครั้งละไม่เกิน {MaxRows:N0} แถว ไฟล์นี้มี {dataRows.Count:N0} แถว");
        }

        var lookups = await LoadLookupsAsync(ct);
        var parsed = dataRows.Select(row =>
        {
            var errors = new Dictionary<string, List<string>>();
            var reader = new RowReader(row, columnOf, errors);
            return (Number: row.RowNumber(), Errors: errors, Reader: reader, Request: ToRequest(reader, lookups));
        }).ToList();

        // One query for the whole file, so a value already in the register is reported under its own column.
        var serials = parsed.Select(p => AssetsService.NormalizeSerial(p.Request.SerialNumber)).OfType<string>().Distinct().ToList();
        var govNumbers = parsed.Select(p => TextNormalize.TrimToNull(p.Request.GovAssetNo)).OfType<string>().Distinct().ToList();
        var existingSerials = await db.Assets.AsNoTracking().Where(a => a.SerialNumber != null && serials.Contains(a.SerialNumber))
            .ToDictionaryAsync(a => a.SerialNumber!, a => a.AssetCode, ct);
        var existingGovNumbers = await db.Assets.AsNoTracking().Where(a => a.GovAssetNo != null && govNumbers.Contains(a.GovAssetNo))
            .ToDictionaryAsync(a => a.GovAssetNo!, a => a.AssetCode, ct);

        var seenSerials = new Dictionary<string, int>(StringComparer.Ordinal);
        var seenGovNumbers = new Dictionary<string, int>(StringComparer.Ordinal);
        var results = new List<(int Row, Dictionary<string, List<string>> Errors, Asset? Asset)>();

        foreach (var (number, errors, reader, request) in parsed)
        {
            foreach (var failure in (await validator.ValidateAsync(request, ct)).Errors)
            {
                var column = FieldColumns.GetValueOrDefault(failure.PropertyName, WholeRow);
                // A value that could not even be read already explains the problem in that column.
                if (!reader.Unreadable.Contains(column))
                {
                    Add(errors, column, failure.ErrorMessage);
                }
            }

            CheckDuplicate(errors, Serial, AssetsService.NormalizeSerial(request.SerialNumber), seenSerials, existingSerials, number);
            CheckDuplicate(errors, GovAssetNo, TextNormalize.TrimToNull(request.GovAssetNo), seenGovNumbers, existingGovNumbers, number);

            Asset? asset = null;
            if (errors.Count == 0)
            {
                try
                {
                    asset = await assets.PrepareNewAsync(request, ct);
                }
                catch (ValidationFailedException ex)
                {
                    Add(errors, FieldColumns.GetValueOrDefault(ex.Field, WholeRow), ex.Message);
                }
                catch (DomainException ex)
                {
                    Add(errors, WholeRow, ex.Message);
                }
            }

            results.Add((number, errors, asset));
        }

        var valid = results.All(r => r.Errors.Count == 0);
        var codesByRow = new Dictionary<int, string>();
        if (valid && !dryRun)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            foreach (var (rowNumber, _, asset) in results)
            {
                asset!.AssetCode = await codes.NextAsync(ct);
                codesByRow[rowNumber] = asset.AssetCode;
                db.Assets.Add(asset);
                assets.AddFirstHolderMovement(asset);
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        return new AssetImportResult(
            dryRun,
            results.Count,
            codesByRow.Count,
            results.Select(r => new AssetImportRow(
                r.Row,
                codesByRow.GetValueOrDefault(r.Row),
                r.Errors.ToDictionary(e => e.Key, e => e.Value.ToArray()))).ToList());
    }

    private static XLWorkbook OpenWorkbook(Stream file)
    {
        if (UnpackedSize(file) > MaxUnpackedBytes)
        {
            throw new ValidationFailedException("file", "ไฟล์มีข้อมูลมากเกินไป กรุณาใช้ไฟล์ Excel (.xlsx) จากแม่แบบ");
        }

        try
        {
            return new XLWorkbook(file);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new ValidationFailedException("file", "อ่านไฟล์ไม่ได้ กรุณาใช้ไฟล์ Excel (.xlsx) จากแม่แบบ");
        }
    }

/// <summary>The total size the zip entries declare; ZipArchive will not unpack an entry past its declared size.</summary>
    private static long UnpackedSize(Stream file)
    {
        try
        {
            using var zip = new System.IO.Compression.ZipArchive(file, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true);
            return zip.Entries.Sum(e => e.Length);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return 0; // Not a zip file: ClosedXML refuses it with the usual message.
        }
        finally
        {
            file.Position = 0;
        }
    }

        private static Dictionary<string, int> ReadHeader(IXLWorksheet sheet)
    {
        var known = Columns.ToDictionary(c => c.Header, c => c, StringComparer.OrdinalIgnoreCase);
        var columnOf = new Dictionary<string, int>();
        foreach (var cell in sheet.Row(1).CellsUsed())
        {
            var header = cell.GetString().Trim().TrimEnd('*').Trim();
            if (known.TryGetValue(header, out var column))
            {
                columnOf.TryAdd(column.Header, cell.Address.ColumnNumber);
            }
        }

        var missing = Columns.Where(c => c.Required && !columnOf.ContainsKey(c.Header)).Select(c => c.Header).ToList();
        if (missing.Count > 0)
        {
            throw new ValidationFailedException("file", $"ไม่พบคอลัมน์ {string.Join(", ", missing)} ในแถวแรก กรุณาใช้แม่แบบ");
        }

        return columnOf;
    }

    private static IEnumerable<IXLRow> DataRows(IXLWorksheet sheet, Dictionary<string, int> columnOf)
    {
        var last = sheet.LastRowUsed()?.RowNumber() ?? 1;
        for (var number = 2; number <= last; number++)
        {
            var row = sheet.Row(number);
            if (columnOf.Values.Any(c => !row.Cell(c).Value.IsBlank && row.Cell(c).GetString().Trim().Length > 0))
            {
                yield return row;
            }
        }
    }

    private static CreateAssetRequest ToRequest(RowReader cells, Lookups lookups)
    {
        var vendorId = cells.Lookup(Vendor, text => lookups.Vendors
            .FirstOrDefault(v => Same(v.VendorCode, text) || Same(v.Name, text))?.Id, "ไม่พบผู้ขายนี้");
        var contractId = cells.Lookup(ContractNo, text => lookups.Contracts
            .FirstOrDefault(c => Same(c.ContractNo, text) && (vendorId is null || c.VendorId == vendorId))?.Id, "ไม่พบสัญญานี้ของผู้ขายในแถวนี้");

        return new CreateAssetRequest(
            CategoryId: cells.Lookup(Category, text => lookups.Categories.FirstOrDefault(c => Same(c.Code, text) || Same(c.Name, text))?.Id, "ไม่พบประเภทนี้") ?? Guid.Empty,
            Brand: cells.Text(Brand) ?? "",
            Model: cells.Text(Model) ?? "",
            Spec: cells.Text(Spec),
            SerialNumber: cells.Text(Serial),
            GovAssetNo: cells.Text(GovAssetNo),
            PurchaseDate: cells.Date(PurchaseDate),
            PurchasePrice: cells.Number(Price),
            VendorId: vendorId,
            ContractId: contractId,
            WarrantyStart: cells.Date(WarrantyStart),
            WarrantyEnd: cells.Date(WarrantyEnd),
            LicenseKey: cells.Text(LicenseKey),
            LicenseExpiry: cells.Date(LicenseExpiry),
            LocationId: cells.Lookup(Location, text => lookups.Locations.FirstOrDefault(l => Same(l.Code, text) || Same(l.Name, text))?.Id, "ไม่พบสถานที่นี้") ?? Guid.Empty,
            DepartmentId: cells.Lookup(Department, text => lookups.Departments.FirstOrDefault(d => Same(d.Code, text) || Same(d.Name, text))?.Id, "ไม่พบหน่วยงานนี้"),
            HolderUserId: cells.Lookup(Holder, text => lookups.Users.FirstOrDefault(u => Same(u.Username, text))?.Id, "ไม่พบผู้ใช้นี้ หรือบัญชีถูกปิด"),
            Status: cells.Lookup(Status, text => Statuses.TryGetValue(text, out var s) ? s : (AssetStatus?)null, "สถานะต้องเป็น ใช้งาน หรือ สำรอง") ?? AssetStatus.Spare,
            NextMaintenanceDate: cells.Date(NextMaintenance),
            QrRaw: null,
            Notes: cells.Text(Notes));
    }

    private static bool Same(string? a, string b) => a is not null && string.Equals(a.Trim(), b, StringComparison.OrdinalIgnoreCase);

    private static void CheckDuplicate(
        Dictionary<string, List<string>> errors, string column, string? value, Dictionary<string, int> seen,
        Dictionary<string, string> existing, int row)
    {
        if (value is null)
        {
            return;
        }

        if (existing.TryGetValue(value, out var assetCode))
        {
            Add(errors, column, $"มีอยู่ในระบบแล้ว ({assetCode})");
        }
        else if (seen.TryGetValue(value, out var first))
        {
            Add(errors, column, $"ซ้ำกับแถวที่ {first}");
        }
        else
        {
            seen[value] = row;
        }
    }

    private static void Add(Dictionary<string, List<string>> errors, string column, string message)
    {
        if (!errors.TryGetValue(column, out var list))
        {
            errors[column] = list = [];
        }

        if (!list.Contains(message))
        {
            list.Add(message);
        }
    }

    private sealed record Named(Guid Id, string Code, string Name);

    private sealed record VendorItem(Guid Id, string? VendorCode, string Name);

    private sealed record ContractItem(Guid Id, string ContractNo, Guid VendorId);

    private sealed record UserItem(Guid Id, string Username);

    private sealed record Lookups(
        List<Named> Categories, List<Named> Locations, List<Named> Departments,
        List<VendorItem> Vendors, List<ContractItem> Contracts, List<UserItem> Users);

    // Active records only, as the asset form offers; the service checks them again when the row is prepared.
    private async Task<Lookups> LoadLookupsAsync(CancellationToken ct) => new(
        await db.AssetCategories.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Code).Select(c => new Named(c.Id, c.Code, c.Name)).ToListAsync(ct),
        await db.Locations.AsNoTracking().Where(l => l.IsActive).OrderBy(l => l.Code).Select(l => new Named(l.Id, l.Code, l.Name)).ToListAsync(ct),
        await db.Departments.AsNoTracking().Where(d => d.IsActive).OrderBy(d => d.Code).Select(d => new Named(d.Id, d.Code, d.Name)).ToListAsync(ct),
        await db.Vendors.AsNoTracking().OrderBy(v => v.Name).Select(v => new VendorItem(v.Id, v.VendorCode, v.Name)).ToListAsync(ct),
        await db.Contracts.AsNoTracking().Select(c => new ContractItem(c.Id, c.ContractNo, c.VendorId)).ToListAsync(ct),
        await db.Users.AsNoTracking().Where(u => u.IsActive).Select(u => new UserItem(u.Id, u.Username)).ToListAsync(ct));

    /// <summary>Reads typed values from one row, recording a message for each cell that cannot be read.</summary>
    private sealed class RowReader(IXLRow row, Dictionary<string, int> columnOf, Dictionary<string, List<string>> errors)
    {
        public HashSet<string> Unreadable { get; } = [];

        private XLCellValue? Value(string column) =>
            columnOf.TryGetValue(column, out var index) && !row.Cell(index).Value.IsBlank ? row.Cell(index).Value : (XLCellValue?)null;

        public string? Text(string column) => Value(column) switch
        {
            null => null,
            { IsNumber: true } v => v.GetNumber().ToString("0.############", CultureInfo.InvariantCulture),
            { IsDateTime: true } v => v.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            var v => TextNormalize.TrimToNull(v.Value.ToString(CultureInfo.InvariantCulture)),
        };

        public DateOnly? Date(string column)
        {
            var value = Value(column);
            if (value is null)
            {
                return null;
            }

            if (value.Value.IsDateTime)
            {
                return DateOnly.FromDateTime(value.Value.GetDateTime());
            }

            if (value.Value.IsNumber)
            {
                // A date cell saved without its format arrives as Excel's day number.
                var number = value.Value.GetNumber();
                if (number is > 0 and < 2958466)
                {
                    return DateOnly.FromDateTime(DateTime.FromOADate(number));
                }
            }
            else if (Text(column) is { } text && ThaiDateParser.ParseDate(text) is { } parsed)
            {
                return parsed;
            }

            Fail(column, "อ่านวันที่ไม่ได้ ใช้รูปแบบ 1/4/2568 หรือ 2025-04-01");
            return null;
        }

        public decimal? Number(string column)
        {
            var value = Value(column);
            if (value is null)
            {
                return null;
            }

            if (value.Value.IsNumber)
            {
                return Math.Round((decimal)value.Value.GetNumber(), AssetRules.PriceScale);
            }

            if (decimal.TryParse(Text(column)?.Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed;
            }

            Fail(column, "ต้องเป็นตัวเลข");
            return null;
        }

        /// <summary>Null when the cell is empty, or (with a message) when the text matches nothing.</summary>
        public T? Lookup<T>(string column, Func<string, T?> find, string notFound) where T : struct
        {
            if (Text(column) is not { } text)
            {
                return null;
            }

            var found = find(text);
            if (found is null)
            {
                Fail(column, notFound);
            }

            return found;
        }

        private void Fail(string column, string message)
        {
            Unreadable.Add(column);
            Add(errors, column, message);
        }
    }
}
