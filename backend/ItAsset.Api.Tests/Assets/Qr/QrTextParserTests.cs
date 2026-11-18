using System.Text.RegularExpressions;
using ItAsset.Api.Modules.Assets.Qr;

namespace ItAsset.Api.Tests.Assets.Qr;

public class QrTextParserTests
{
    private static readonly string Sample =
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", "Qr", "Fixtures", "mission-info-hp-prodesk.txt"))
            .Replace("\r\n", "\n");

    [Fact]
    public void Parses_mission_info_sample()
    {
        var result = QrTextParser.Parse(Sample);

        result.SerialNumber.Should().Be("4CE509C1PX");
        result.Brand.Should().Be("HP");
        result.Model.Should().Be("ProDesk 400 G9 Small Form Factor");
        result.WarrantyStart.Should().Be(new DateOnly(2025, 4, 1));
        result.WarrantyEnd.Should().Be(new DateOnly(2028, 3, 31));
        result.ContractNo.Should().Be("จพ.(สบส.) 038/2568");
        result.VendorName.Should().Be("บริษัท มิชชั่น อินโฟ เทคโนโลยี จำกัด");
        result.VendorCode.Should().Be("SO-SM0168002");
        result.ServiceDeskPhone.Should().Be("Voice 1133/Tel.02-202-1133");
        result.DepartmentName.Should().Be("ฝ่ายพัฒนาระบบธุรกิจหลัก");
        result.SpecExtras.Should().Be("ขนาดหน้าจอ: 23.8 นิ้ว (PC Type2)");
        result.SystemAssetCode.Should().BeNull();
        result.UnreadWarranty.Should().BeNull();
        result.IsRecognized.Should().BeTrue();
    }

    [Theory]
    [InlineData("วันหมดประกัน : 31 มีนาคม 2571")]
    [InlineData("ประกันถึง : 31 มี.ค. 71")]
    [InlineData("Warranty expires: 2028-03-31")]
    public void A_single_end_date_fills_only_the_warranty_end(string text)
    {
        var result = QrTextParser.Parse(text);

        result.WarrantyStart.Should().BeNull();
        result.WarrantyEnd.Should().Be(new DateOnly(2028, 3, 31));
        result.UnreadWarranty.Should().BeNull();
    }

    [Fact]
    public void A_single_start_date_fills_only_the_warranty_start()
    {
        var result = QrTextParser.Parse("วันเริ่มรับประกัน : 1 เมษายน 2568");

        result.WarrantyStart.Should().Be(new DateOnly(2025, 4, 1));
        result.WarrantyEnd.Should().BeNull();
        result.UnreadWarranty.Should().BeNull();
    }

    [Theory]
    [InlineData("ระยะเวลารับประกัน : 3 ปี", "3 ปี")]
    [InlineData("Warranty: see contract", "see contract")]
    [InlineData("วันเริ่ม-วันครบกำหนดการรับประกัน : 1 เมษายน 2568", "1 เมษายน 2568")]
    public void Warranty_text_that_cannot_be_read_is_reported(string text, string unread)
    {
        var result = QrTextParser.Parse(text);

        result.WarrantyStart.Should().BeNull();
        result.WarrantyEnd.Should().BeNull();
        result.UnreadWarranty.Should().Be(unread);
    }

    [Fact]
    public void Same_result_for_crlf_fullwidth_colon_blank_lines_and_trailing_spaces()
    {
        var firstColon = new Regex("^([^:\n]*):", RegexOptions.Multiline);
        var messy = firstColon.Replace(Sample, "$1：");
        messy = messy.Replace("\n", "   \r\n");
        messy = "\r\n\r\n" + messy.Replace("สัญญาบริการ", "\r\nสัญญาบริการ");

        QrTextParser.Parse(messy).Should().Be(QrTextParser.Parse(Sample));
    }

    [Theory]
    [InlineData("https://itam.example.go.th/a/IT-000123")]
    [InlineData("http://localhost:5173/a/IT-000123/")]
    [InlineData("IT-000123")]
    public void System_url_returns_asset_code_only(string text)
    {
        var result = QrTextParser.Parse(text);

        result.SystemAssetCode.Should().Be("IT-000123");
        result.SerialNumber.Should().BeNull();
        result.IsRecognized.Should().BeTrue();
    }

    [Fact]
    public void English_labels()
    {
        var result = QrTextParser.Parse("S/N: abc123\nModel: Latitude 5440");

        result.SerialNumber.Should().Be("ABC123");
        result.Model.Should().Be("Latitude 5440");
        result.Brand.Should().BeNull();
    }

    [Fact]
    public void Brand_model_label_splits_first_word()
    {
        var result = QrTextParser.Parse("ยี่ห้อ/รุ่น: Dell OptiPlex 7010");

        result.Brand.Should().Be("Dell");
        result.Model.Should().Be("OptiPlex 7010");
    }

    [Fact]
    public void Separate_brand_and_model_labels()
    {
        var result = QrTextParser.Parse("ยี่ห้อ: Lenovo\nรุ่น: ThinkPad E14");

        result.Brand.Should().Be("Lenovo");
        result.Model.Should().Be("ThinkPad E14");
    }

    [Fact]
    public void Service_desk_value_on_same_line()
    {
        QrTextParser.Parse("Service Desk : 02-123-4567").ServiceDeskPhone.Should().Be("02-123-4567");
    }

    [Fact]
    public void Value_containing_a_colon_is_kept_whole()
    {
        QrTextParser.Parse("หมายเหตุ: เวลา 10:30 น.").SpecExtras.Should().Be("หมายเหตุ: เวลา 10:30 น.");
    }

    [Fact]
    public void Vendor_line_without_a_code_keeps_the_name()
    {
        var result = QrTextParser.Parse("ACME Co., Ltd\nS/N: 1");

        result.VendorName.Should().Be("ACME Co., Ltd");
        result.VendorCode.Should().BeNull();
    }

    [Fact]
    public void Label_containing_intel_is_not_a_phone_number()
    {
        var result = QrTextParser.Parse("Intel: Core i5");

        result.ServiceDeskPhone.Should().BeNull();
        result.SpecExtras.Should().Be("Intel: Core i5");
    }

    [Theory]
    [InlineData("hello world")]
    [InlineData("https://example.com/product/123")]
    [InlineData("")]
    [InlineData("   \n  ")]
    public void Unrecognized_text(string text)
    {
        QrTextParser.Parse(text).IsRecognized.Should().BeFalse();
    }
}
