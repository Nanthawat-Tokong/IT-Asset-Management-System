using BCrypt.Net;

namespace ItAsset.Api.Infrastructure.Auth;

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);

    /// <summary>Takes as long as a real Verify, so a missing account cannot be detected by timing.</summary>
    void VerifyAgainstDummy(string password);
}

public sealed class PasswordHasher(int workFactor = PasswordHasher.DefaultWorkFactor) : IPasswordHasher
{
    public const int DefaultWorkFactor = 12;

    private readonly Lazy<string> _dummyHash = new(() => BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString(), workFactor));

    public string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password, workFactor);

    public bool Verify(string password, string hash)
    {
        // Accounts without a local password (for example a future LDAP user) can never match.
        if (string.IsNullOrEmpty(hash))
        {
            return false;
        }

        try
        {
            return BCrypt.Net.BCrypt.Verify(password, hash);
        }
        catch (SaltParseException)
        {
            return false;
        }
    }

    public void VerifyAgainstDummy(string password) => Verify(password, _dummyHash.Value);
}
