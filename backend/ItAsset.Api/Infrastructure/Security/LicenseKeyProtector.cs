using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace ItAsset.Api.Infrastructure.Security;

/// <summary>Encryption keys come from configuration and are never stored in the database.</summary>
public sealed class LicenseKeyOptions
{
    public const string Section = "LicenseKeys";
    public const int KeyBytes = 32;

    /// <summary>The key used for new values. Older keys stay listed so existing values can still be read.</summary>
    public int ActiveKeyId { get; set; }

    /// <summary>Key id to Base64 of 32 random bytes.</summary>
    public Dictionary<int, string> Keys { get; set; } = [];

    /// <summary>
    /// Keeps writing the old plain text column during the move to encryption, so a rollback loses nothing.
    /// Turn off once every value is encrypted and verified.
    /// </summary>
    public bool KeepPlaintextCopy { get; set; } = true;

    public bool HasValidKeys => Keys.ContainsKey(ActiveKeyId) && Keys.Values.All(key => TryDecode(key, out _));

    internal static bool TryDecode(string key, out byte[] bytes)
    {
        bytes = new byte[KeyBytes];
        return Convert.TryFromBase64String(key, bytes, out var written) && written == KeyBytes;
    }
}

public interface ILicenseKeyProtector
{
    string Protect(Guid assetId, string licenseKey);

    /// <exception cref="CryptographicException">The value is damaged, belongs elsewhere, or its key is missing.</exception>
    string Unprotect(Guid assetId, string protectedValue);
}

/// <summary>
/// AES-256-GCM. A value is written as <c>v1.keyId.nonce.ciphertext.tag</c>. The asset id is authenticated
/// with it, so a value copied onto another asset cannot be opened.
/// </summary>
public sealed class LicenseKeyProtector(IOptions<LicenseKeyOptions> options) : ILicenseKeyProtector
{
    private const string Version = "v1";
    private const int PartCount = 5;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    public string Protect(Guid assetId, string licenseKey)
    {
        var keyId = options.Value.ActiveKeyId;
        var plain = Encoding.UTF8.GetBytes(licenseKey);
        var nonce = RandomNumberGenerator.GetBytes(NonceBytes);
        var cipher = new byte[plain.Length];
        var tag = new byte[TagBytes];

        using (var aes = new AesGcm(KeyFor(keyId), TagBytes))
        {
            aes.Encrypt(nonce, plain, cipher, tag, AssociatedData(assetId, keyId));
        }

        CryptographicOperations.ZeroMemory(plain);
        return string.Join(
            '.',
            Version,
            keyId.ToString(CultureInfo.InvariantCulture),
            Base64Url.EncodeToString(nonce),
            Base64Url.EncodeToString(cipher),
            Base64Url.EncodeToString(tag));
    }

    public string Unprotect(Guid assetId, string protectedValue)
    {
        var parts = protectedValue.Split('.');
        if (parts.Length != PartCount
            || parts[0] != Version
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var keyId))
        {
            throw new CryptographicException("The protected value is not in a known format.");
        }

        try
        {
            var nonce = Base64Url.DecodeFromChars(parts[2]);
            var cipher = Base64Url.DecodeFromChars(parts[3]);
            var tag = Base64Url.DecodeFromChars(parts[4]);
            var plain = new byte[cipher.Length];

            using var aes = new AesGcm(KeyFor(keyId), TagBytes);
            aes.Decrypt(nonce, cipher, tag, plain, AssociatedData(assetId, keyId));

            var licenseKey = Encoding.UTF8.GetString(plain);
            CryptographicOperations.ZeroMemory(plain);
            return licenseKey;
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException)
        {
            throw new CryptographicException("The protected value is damaged.", exception);
        }
    }

    private byte[] KeyFor(int keyId)
    {
        if (options.Value.Keys.TryGetValue(keyId, out var key) && LicenseKeyOptions.TryDecode(key, out var bytes))
        {
            return bytes;
        }

        throw new CryptographicException($"Encryption key {keyId} is not configured.");
    }

    private static byte[] AssociatedData(Guid assetId, int keyId) =>
        Encoding.UTF8.GetBytes(FormattableString.Invariant($"itasset:license-key:{Version}:{assetId:N}:{keyId}"));
}
