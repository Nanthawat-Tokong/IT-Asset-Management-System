using System.Security.Cryptography;
using System.Text;
using ItAsset.Api.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace ItAsset.Api.Tests.Infrastructure;

public class LicenseKeyProtectorTests
{
    private const string LicenseKey = "AAAAA-BBBBB-CCCCC-DDDDD";

    private static readonly Guid AssetId = Guid.CreateVersion7();
    private static readonly string FirstKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    private static readonly string SecondKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static LicenseKeyProtector Protector(int activeKeyId = 1, Dictionary<int, string>? keys = null) =>
        new(Options.Create(new LicenseKeyOptions
        {
            ActiveKeyId = activeKeyId,
            Keys = keys ?? new Dictionary<int, string> { [1] = FirstKey },
        }));

    [Theory]
    [InlineData(LicenseKey)]
    [InlineData("คีย์ภาษาไทย-๑๒๓")]
    public void Protected_value_opens_back_to_the_original(string value)
    {
        var protector = Protector();

        protector.Unprotect(AssetId, protector.Protect(AssetId, value)).Should().Be(value);
    }

    [Fact]
    public void Protected_value_does_not_contain_the_key_and_differs_every_time()
    {
        var protector = Protector();

        var first = protector.Protect(AssetId, LicenseKey);
        var second = protector.Protect(AssetId, LicenseKey);

        first.Should().NotContain(LicenseKey).And.NotBe(second);
        Encoding.UTF8.GetString(Convert.FromBase64String(first.Split('.')[3].Replace('-', '+').Replace('_', '/').PadRight(32, '='))).Should().NotContain("AAAAA");
    }

    [Fact]
    public void Changed_ciphertext_is_refused()
    {
        var protector = Protector();
        var parts = protector.Protect(AssetId, LicenseKey).Split('.');
        parts[3] = (parts[3][0] == 'A' ? 'B' : 'A') + parts[3][1..];

        protector.Invoking(p => p.Unprotect(AssetId, string.Join('.', parts))).Should().Throw<CryptographicException>();
    }

    [Fact]
    public void Value_copied_to_another_asset_is_refused()
    {
        var protector = Protector();

        protector.Invoking(p => p.Unprotect(Guid.CreateVersion7(), p.Protect(AssetId, LicenseKey))).Should().Throw<CryptographicException>();
    }

    [Fact]
    public void Value_from_a_key_that_is_not_configured_is_refused()
    {
        var value = Protector(2, new Dictionary<int, string> { [2] = SecondKey }).Protect(AssetId, LicenseKey);

        Protector().Invoking(p => p.Unprotect(AssetId, value)).Should().Throw<CryptographicException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-protected")]
    [InlineData("v9.1.a.b.c")]
    [InlineData("v1.x.a.b.c")]
    public void Malformed_value_is_refused(string value)
    {
        Protector().Invoking(p => p.Unprotect(AssetId, value)).Should().Throw<CryptographicException>();
    }

    [Fact]
    public void Old_values_still_open_after_the_active_key_changes()
    {
        var keys = new Dictionary<int, string> { [1] = FirstKey, [2] = SecondKey };
        var oldValue = Protector(1, keys).Protect(AssetId, LicenseKey);
        var rotated = Protector(2, keys);

        rotated.Unprotect(AssetId, oldValue).Should().Be(LicenseKey);
        rotated.Protect(AssetId, LicenseKey).Should().StartWith("v1.2.");
    }

    [Fact]
    public void Parallel_use_gives_correct_results()
    {
        var protector = Protector();

        Parallel.For(0, 200, i =>
        {
            var value = $"KEY-{i}";
            protector.Unprotect(AssetId, protector.Protect(AssetId, value)).Should().Be(value);
        });
    }

    [Fact]
    public void Options_need_a_32_byte_active_key()
    {
        new LicenseKeyOptions { ActiveKeyId = 1, Keys = new() { [1] = FirstKey } }.HasValidKeys.Should().BeTrue();
        new LicenseKeyOptions().HasValidKeys.Should().BeFalse();
        new LicenseKeyOptions { ActiveKeyId = 2, Keys = new() { [1] = FirstKey } }.HasValidKeys.Should().BeFalse();
        new LicenseKeyOptions { ActiveKeyId = 1, Keys = new() { [1] = Convert.ToBase64String(new byte[16]) } }.HasValidKeys.Should().BeFalse();
        new LicenseKeyOptions { ActiveKeyId = 1, Keys = new() { [1] = "not base64!" } }.HasValidKeys.Should().BeFalse();
    }
}
