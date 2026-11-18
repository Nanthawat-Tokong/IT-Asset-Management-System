using System.Text.Json;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets.Qr;

namespace ItAsset.Api.Tests.Assets.Qr;

public class LicenseKeyTextTests
{
    private const string Key = "AAAAA-BBBBB-CCCCC";

    [Theory]
    [InlineData("License Key: AAAAA-BBBBB-CCCCC")]
    [InlineData("license key : AAAAA-BBBBB-CCCCC")]
    [InlineData("LICENSE KEY：AAAAA-BBBBB-CCCCC")]
    [InlineData("Licence Key = AAAAA-BBBBB-CCCCC")]
    [InlineData("License: AAAAA-BBBBB-CCCCC")]
    [InlineData("License No.: AAAAA-BBBBB-CCCCC")]
    [InlineData("Product Key: AAAAA-BBBBB-CCCCC")]
    [InlineData("Activation Code: AAAAA-BBBBB-CCCCC")]
    [InlineData("Serial Key: AAAAA-BBBBB-CCCCC")]
    [InlineData("CD Key: AAAAA-BBBBB-CCCCC")]
    [InlineData("ไลเซนส์ : AAAAA-BBBBB-CCCCC")]
    [InlineData("รหัสไลเซนส์: AAAAA-BBBBB-CCCCC")]
    [InlineData("คีย์ผลิตภัณฑ์: AAAAA-BBBBB-CCCCC")]
    [InlineData("คีย์: AAAAA-BBBBB-CCCCC")]
    [InlineData("License Key AAAAA-BBBBB-CCCCC")]
    public void Finds_and_masks_a_labelled_key(string line)
    {
        var text = $"ยี่ห้อ: Microsoft\r\n{line}\r\nรุ่น: Office";

        LicenseKeyText.Extract(text).Should().Be(Key);
        var redacted = LicenseKeyText.Redact(text)!;
        redacted.Should().NotContain(Key).And.Contain(LicenseKeyText.Mask);
        redacted.Should().StartWith("ยี่ห้อ: Microsoft\r\n").And.EndWith("\r\nรุ่น: Office");
    }

    [Theory]
    [InlineData("S/N: ABC123")]
    [InlineData("Model: License Server 2022")]
    [InlineData("License Expiry: 2028-03-31")]
    [InlineData("วันหมดอายุไลเซนส์ : 31 มีนาคม 2571")]
    [InlineData("คีย์บอร์ด: Logitech")]
    public void Leaves_other_lines_alone(string line)
    {
        LicenseKeyText.Extract(line).Should().BeNull();
        LicenseKeyText.Redact(line).Should().Be(line);
    }

    [Fact]
    public void Masked_text_is_not_mistaken_for_a_key_and_stays_the_same()
    {
        var masked = LicenseKeyText.Redact($"License Key: {Key}")!;

        LicenseKeyText.Extract(masked).Should().BeNull();
        LicenseKeyText.Redact(masked).Should().Be(masked);
    }

    [Fact]
    public void Masks_a_known_key_wherever_it_appears()
    {
        LicenseKeyText.Redact($"ติดตั้งด้วย {Key.ToLowerInvariant()} แล้ว", Key).Should().Be("ติดตั้งด้วย *** แล้ว");
    }

    [Fact]
    public void A_very_short_known_key_does_not_damage_ordinary_text()
    {
        LicenseKeyText.Redact("Office 2021", "Off").Should().Be("Office 2021");
    }

    [Fact]
    public void Missing_text_stays_missing()
    {
        LicenseKeyText.Redact(null).Should().BeNull();
        LicenseKeyText.Extract(null).Should().BeNull();
    }

    [Fact]
    public void Parser_reports_a_key_without_returning_it()
    {
        var result = QrTextParser.Parse($"ยี่ห้อ: Microsoft\nLicense Key: {Key}");

        result.HasLicenseKey.Should().BeTrue();
        result.SpecExtras.Should().BeNull();
        result.Brand.Should().Be("Microsoft");
        JsonSerializer.Serialize(result, ApiJson.Options).Should().NotContain(Key);
    }

    [Fact]
    public void A_sticker_with_only_a_key_counts_as_recognized()
    {
        QrTextParser.Parse($"Product Key: {Key}").IsRecognized.Should().BeTrue();
    }

    [Fact]
    public void Sticker_without_a_key_reports_none()
    {
        QrTextParser.Parse("S/N: ABC").HasLicenseKey.Should().BeFalse();
    }
}
