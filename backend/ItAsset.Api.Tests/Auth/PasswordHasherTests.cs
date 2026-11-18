using ItAsset.Api.Infrastructure.Auth;

namespace ItAsset.Api.Tests.Auth;

public class PasswordHasherTests
{
    [Fact]
    public void Default_work_factor_is_12()
    {
        new PasswordHasher().Hash("Passw0rd!").Should().Contain("$12$");
    }

    [Fact]
    public void Verify_accepts_only_the_original_password()
    {
        var hasher = new PasswordHasher(workFactor: 4);
        var hash = hasher.Hash("Passw0rd!");

        hasher.Verify("Passw0rd!", hash).Should().BeTrue();
        hasher.Verify("passw0rd!", hash).Should().BeFalse();
    }

    [Fact]
    public void Verify_returns_false_for_a_value_that_is_not_a_hash()
    {
        new PasswordHasher(workFactor: 4).Verify("Passw0rd!", "").Should().BeFalse();
    }
}
