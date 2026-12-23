using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Assets;

[Collection(ApiCollection.Name)]
public class AssetImportTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Url = "/api/v1/assets/import";
    private const string Secret = "ABCDE-FGHIJ-KLMNO-PQRST";
    private HttpClient _staff = null!;

    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        await factory.Data.CreateCategoryAsync("PC");
        await factory.Data.CreateCategoryAsync("SW", ItAsset.Api.Modules.MasterData.Categories.CategoryKind.Software, govCodePrefix: null);
        await factory.Data.CreateLocationAsync("L1");
        await factory.Data.CreateDepartmentAsync("IT", "ฝ่ายเทคโนโลยีสารสนเทศ");
        await factory.Data.CreateVendorAsync("บริษัท ผู้ขาย จำกัด", vendorCode: "V01");
        _staff = await factory.CreateClientAsAsync(UserRole.Staff);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static Dictionary<string, object?> Row(params (string Column, object? Value)[] cells) =>
        cells.ToDictionary(c => c.Column, c => c.Value);

    private static Dictionary<string, object?> ValidRow(string serial) => Row(
        ("ประเภท", "PC"), ("ยี่ห้อ", "Dell"), ("รุ่น", "OptiPlex 7010"), ("Serial Number", serial),
        ("สถานที่", "สถานที่ L1"), ("สถานะ", "สำรอง"));

    /// <summary>An .xlsx with the template's header row; values may be text, numbers or real date cells.</summary>
    private static byte[] Workbook(params Dictionary<string, object?>[] rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("ทรัพย์สิน");
        var columns = AssetImportService.Columns.Select(c => c.Header).ToList();
        for (var c = 0; c < columns.Count; c++)
        {
            sheet.Cell(1, c + 1).Value = columns[c] + (AssetImportService.Columns[c].Required ? " *" : "");
        }

        for (var r = 0; r < rows.Length; r++)
        {
            foreach (var (column, value) in rows[r])
            {
                var cell = sheet.Cell(r + 2, columns.IndexOf(column) + 1);
                cell.Value = value switch
                {
                    null => Blank.Value,
                    DateTime date => date,
                    double number => number,
                    _ => value.ToString(),
                };
            }
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private async Task<HttpResponseMessage> PostAsync(byte[] file, bool dryRun, HttpClient? client = null, string fileName = "assets.xlsx")
    {
        using var content = new MultipartFormDataContent();
        var part = new ByteArrayContent(file);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        content.Add(part, "file", fileName);
        return await (client ?? _staff).PostAsync($"{Url}?dryRun={dryRun.ToString().ToLowerInvariant()}", content);
    }

    private static async Task<JsonObject> ResultAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
    }

    private static Dictionary<string, string[]> ErrorsOfRow(JsonObject result, int row) =>
        result["rows"]!.AsArray().Single(r => (int)r!["row"]! == row)!["errors"]!.AsObject()
            .ToDictionary(e => e.Key, e => e.Value!.AsArray().Select(m => (string)m!).ToArray());

    private Task<long> SequenceValueAsync() => factory.QueryAsync(db =>
        db.Database.SqlQuery<long>($"SELECT last_value AS \"Value\" FROM asset_code_seq").Single());

    [Fact]
    public async Task The_template_lists_every_column_and_the_codes_that_can_be_used()
    {
        var response = await _staff.GetAsync($"{Url}/template");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        using var workbook = new XLWorkbook(await response.Content.ReadAsStreamAsync());
        var headers = workbook.Worksheet(1).Row(1).CellsUsed().Select(c => c.GetString()).ToList();
        headers.Should().HaveCount(AssetImportService.Columns.Count).And.Contain("ประเภท *").And.Contain("Serial Number");
        var codes = string.Join("|", workbook.Worksheet(2).CellsUsed().Select(c => c.GetString()));
        codes.Should().Contain("PC").And.Contain("L1").And.Contain("IT").And.Contain("สำรอง");
    }

    [Fact]
    public async Task A_trial_run_checks_the_file_but_saves_nothing_and_uses_no_asset_numbers()
    {
        var before = await SequenceValueAsync();

        var result = await ResultAsync(await PostAsync(Workbook(ValidRow("SN-1"), ValidRow("SN-2")), dryRun: true));

        ((bool)result["dryRun"]!).Should().BeTrue();
        ((int)result["total"]!).Should().Be(2);
        ((int)result["imported"]!).Should().Be(0);
        result["rows"]!.AsArray().Should().OnlyContain(r => r!["errors"]!.AsObject().Count == 0);
        (await factory.QueryAsync(db => db.Assets.Count())).Should().Be(0);
        (await SequenceValueAsync()).Should().Be(before);
    }

    [Fact]
    public async Task An_import_creates_every_asset_with_its_fields_and_one_audit_entry_each()
    {
        var row = Row(
            ("ประเภท", "ประเภท SW"), ("ยี่ห้อ", "Microsoft"), ("รุ่น", "Office 2024"), ("Serial Number", "lic-001"),
            ("เลขครุภัณฑ์", "7440-001-0001/68"), ("วันที่ซื้อ", "1/4/2568"), ("ราคา", 15900.5),
            ("ผู้ขาย", "V01"), ("เริ่มประกัน", new DateTime(2025, 4, 1)), ("สิ้นสุดประกัน", "2028-03-31"),
            ("License Key", Secret), ("สถานที่", "L1"), ("หน่วยงาน", "ฝ่ายเทคโนโลยีสารสนเทศ"),
            ("ผู้ถือครอง", null), ("สถานะ", "ใช้งาน"), ("หมายเหตุ", "นำเข้าจากทะเบียนเดิม"));

        var result = await ResultAsync(await PostAsync(Workbook(row, ValidRow("SN-9")), dryRun: false));

        ((int)result["imported"]!).Should().Be(2);
        var codes = result["rows"]!.AsArray().Select(r => (string)r!["assetCode"]!).ToList();
        codes.Should().OnlyHaveUniqueItems().And.OnlyContain(c => c.StartsWith("IT-"));
        var asset = await factory.QueryAsync(db => db.Assets.Include(a => a.Category).Include(a => a.Department).Include(a => a.Vendor)
            .Single(a => a.AssetCode == codes[0]));
        asset.Category.Code.Should().Be("SW");
        asset.SerialNumber.Should().Be(AssetsService.NormalizeSerial("lic-001"));
        asset.GovAssetNo.Should().Be("7440-001-0001/68");
        asset.PurchaseDate.Should().Be(new DateOnly(2025, 4, 1));
        asset.PurchasePrice.Should().Be(15900.5m);
        asset.Vendor!.VendorCode.Should().Be("V01");
        asset.WarrantyStart.Should().Be(new DateOnly(2025, 4, 1));
        asset.WarrantyEnd.Should().Be(new DateOnly(2028, 3, 31));
        asset.Department!.Code.Should().Be("IT");
        asset.Status.Should().Be(AssetStatus.InUse);
        asset.Notes.Should().Be("นำเข้าจากทะเบียนเดิม");
        asset.LicenseKeyEncrypted.Should().NotBeNullOrEmpty();

        var audits = await factory.QueryAsync(db => db.AuditLogs.Where(a => a.EntityType == nameof(Asset) && a.Action == AuditAction.Create).ToList());
        audits.Should().HaveCount(2);
        audits.Should().OnlyContain(a => (a.After ?? "").Contains(Secret) == false);
        result.ToJsonString().Should().NotContain(Secret);
    }

    [Fact]
    public async Task An_imported_asset_with_a_holder_starts_its_history_with_that_assignment()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var row = ValidRow("SN-H1");
        row["ผู้ถือครอง"] = holder.Username;
        row["สถานะ"] = "ใช้งาน";

        var result = await ResultAsync(await PostAsync(Workbook(row), dryRun: false));

        ((int)result["imported"]!).Should().Be(1);
        var movement = await factory.QueryAsync(db => db.AssetMovements.AsNoTracking().Single());
        movement.ToHolderId.Should().Be(holder.Id);
        movement.FromHolderId.Should().BeNull();
    }

    [Fact]
    public async Task Every_problem_is_reported_by_row_and_column_and_nothing_is_saved()
    {
        await factory.Data.CreateAssetAsync(a => a.SerialNumber = AssetsService.NormalizeSerial("EXISTING"));
        var before = await factory.QueryAsync(db => db.Assets.Count());

        var result = await ResultAsync(await PostAsync(Workbook(
            ValidRow("OK-1"),
            Row(("ประเภท", "NOPE"), ("รุ่น", "X"), ("สถานที่", "L1"), ("สถานะ", "สำรอง")),
            Row(("ประเภท", "PC"), ("ยี่ห้อ", "HP"), ("รุ่น", "X"), ("สถานที่", "L1"), ("สถานะ", "หาย"), ("วันที่ซื้อ", "เมื่อวาน")),
            ValidRow("DUP-1"),
            ValidRow("DUP-1"),
            ValidRow("EXISTING")), dryRun: false));

        ((int)result["imported"]!).Should().Be(0);
        ErrorsOfRow(result, 2).Should().BeEmpty();
        ErrorsOfRow(result, 3).Should().ContainKeys("ประเภท", "ยี่ห้อ");
        ErrorsOfRow(result, 4).Should().ContainKeys("สถานะ", "วันที่ซื้อ");
        ErrorsOfRow(result, 5).Should().BeEmpty();
        ErrorsOfRow(result, 6).Should().ContainKey("Serial Number");
        ErrorsOfRow(result, 7).Should().ContainKey("Serial Number");
        (await factory.QueryAsync(db => db.Assets.Count())).Should().Be(before);
    }

    [Fact]
    public async Task A_file_that_is_not_a_spreadsheet_is_refused()
    {
        var response = await PostAsync("not a workbook"u8.ToArray(), dryRun: true, fileName: "assets.xlsx");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey("file");
    }

    [Fact]
    public async Task A_small_file_that_unpacks_to_a_huge_one_is_refused_before_it_is_read()
    {
        using var file = new MemoryStream();
        file.Write(Workbook(ValidRow("S1")));
        using (var zip = new System.IO.Compression.ZipArchive(file, System.IO.Compression.ZipArchiveMode.Update, leaveOpen: true))
        await using (var padding = zip.CreateEntry("xl/padding.bin", System.IO.Compression.CompressionLevel.Optimal).Open())
        {
            var zeros = new byte[1024 * 1024];
            for (var i = 0; i <= AssetImportService.MaxUnpackedBytes / zeros.Length; i++) padding.Write(zeros);
        }

        file.Length.Should().BeLessThan(AssetImportService.MaxFileBytes);
        var response = await PostAsync(file.ToArray(), dryRun: true);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey("file");
    }

    [Fact]
    public async Task A_file_with_too_many_rows_is_refused()
    {
        var rows = Enumerable.Range(1, AssetImportService.MaxRows + 1).Select(i => ValidRow($"S{i}")).ToArray();

        var response = await PostAsync(Workbook(rows), dryRun: true);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey("file");
    }

    [Fact]
    public async Task A_general_user_cannot_import_or_download_the_template()
    {
        var user = await factory.CreateClientAsAsync(UserRole.User);

        (await PostAsync(Workbook(ValidRow("U-1")), dryRun: true, user)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await user.GetAsync($"{Url}/template")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
