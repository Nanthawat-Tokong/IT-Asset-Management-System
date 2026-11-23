using System.Text;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using ItAsset.Api.Modules.Auth.Ldap;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ItAsset.Api.Tests.Auth;

/// <summary>One OpenLDAP server for the whole class, seeded with one person and one group.</summary>
public sealed class LdapServer : IAsyncLifetime
{
    public const string BaseDn = "dc=example,dc=org";
    public const string Password = "Secret-pass1";
    public const string ThaiName = "สมชาย ใจดี";

    public IContainer Container { get; } = new ContainerBuilder("osixia/openldap:1.5.0")
        .WithEnvironment("LDAP_ORGANISATION", "Example")
        .WithEnvironment("LDAP_DOMAIN", "example.org")
        .WithEnvironment("LDAP_ADMIN_PASSWORD", "admin")
        .WithEnvironment("LDAP_TLS", "false")
        .WithPortBinding(389, true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("slapd starting"))
        .Build();

    public async Task InitializeAsync()
    {
        await Container.StartAsync();
        var thai = Convert.ToBase64String(Encoding.UTF8.GetBytes(ThaiName));
        var seed = $"""
            dn: ou=people,{BaseDn}
            objectClass: organizationalUnit
            ou: people

            dn: ou=groups,{BaseDn}
            objectClass: organizationalUnit
            ou: groups

            dn: ou=contractors,{BaseDn}
            objectClass: organizationalUnit
            ou: contractors

            dn: uid=somchai,ou=contractors,{BaseDn}
            objectClass: inetOrgPerson
            uid: somchai
            cn: Another Somchai
            sn: Other
            displayName: Another Somchai
            mail: other@example.org
            userPassword: Other-pass1

            dn: uid=somchai,ou=people,{BaseDn}
            objectClass: inetOrgPerson
            uid: somchai
            cn: Somchai Jaidee
            sn: Jaidee
            displayName:: {thai}
            mail: somchai@example.org
            userPassword: {Password}

            dn: cn=it-staff,ou=groups,{BaseDn}
            objectClass: groupOfNames
            cn: it-staff
            member: uid=somchai,ou=people,{BaseDn}

            dn: cn=it-admins,ou=groups,{BaseDn}
            objectClass: groupOfNames
            cn: it-admins
            member: uid=somchai,ou=contractors,{BaseDn}

            """;
        // The image lets a person read only their own entry. Most organisation directories let any signed-in
        // person read the directory, so that is what the tests use (the strict case is covered separately).
        var access = $$"""
            dn: olcDatabase={1}mdb,cn=config
            changetype: modify
            replace: olcAccess
            olcAccess: {0}to attrs=userPassword,shadowLastChange by self write by dn="cn=admin,{{BaseDn}}" write by anonymous auth by * none
            olcAccess: {1}to * by self read by dn="cn=admin,{{BaseDn}}" write by users read by * none

            """;
        await Container.CopyAsync(Encoding.UTF8.GetBytes(seed.ReplaceLineEndings("\n")), "/tmp/seed.ldif");
        await Container.CopyAsync(Encoding.UTF8.GetBytes(access.ReplaceLineEndings("\n")), "/tmp/access.ldif");

        // slapd restarts once while the image configures itself, so each step is retried until it lands.
        await RetryAsync(["ldapadd", "-x", "-H", "ldap://localhost", "-D", $"cn=admin,{BaseDn}", "-w", "admin", "-f", "/tmp/seed.ldif"]);
        await RetryAsync(["ldapmodify", "-Y", "EXTERNAL", "-H", "ldapi:///", "-f", "/tmp/access.ldif"]);
    }

    private async Task RetryAsync(string[] command)
    {
        ExecResult result = default!;
        for (var attempt = 0; attempt < 30; attempt++)
        {
            result = await Container.ExecAsync(command);
            if (result.ExitCode == 0)
            {
                return;
            }

            await Task.Delay(1000);
        }

        throw new InvalidOperationException($"{command[0]} failed: {result.Stderr}");
    }

    public Task DisposeAsync() => Container.DisposeAsync().AsTask();
}

/// <summary>The real LDAP client against a real OpenLDAP server.</summary>
public class LdapDirectoryTests(LdapServer server) : IClassFixture<LdapServer>
{
    private const string BaseDn = LdapServer.BaseDn;
    private const string Password = LdapServer.Password;
    private const string ThaiName = LdapServer.ThaiName;

    private NovellLdapDirectory Directory(Action<LdapOptions>? customize = null, ILogger<NovellLdapDirectory>? logger = null)
    {
        var options = new LdapOptions
        {
            Enabled = true,
            Host = server.Container.Hostname,
            Port = server.Container.GetMappedPublicPort(389),
            UserDnTemplate = $"uid={{0}},ou=people,{BaseDn}",
            SearchBase = $"ou=people,{BaseDn}",
            GroupSearchBase = $"ou=groups,{BaseDn}",
        };
        customize?.Invoke(options);
        return new NovellLdapDirectory(Options.Create(options), logger ?? NullLogger<NovellLdapDirectory>.Instance);
    }

    [Fact]
    public async Task The_server_says_who_signed_in_so_nothing_is_guessed()
    {
        // Every detail that cannot be read is logged as a warning, the "Who am I?" answer included.
        var logger = new WarningLogger();

        var identity = await Directory(logger: logger).AuthenticateAsync("somchai", Password, CancellationToken.None);

        identity!.Groups.Should().NotBeEmpty();
        logger.Warnings.Should().BeEmpty();
    }

    private sealed class WarningLogger : ILogger<NovellLdapDirectory>
    {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }

    [Fact]
    public async Task The_right_password_returns_the_person_with_name_mail_and_groups()
    {
        var identity = await Directory().AuthenticateAsync("somchai", Password, CancellationToken.None);

        identity.Should().NotBeNull();
        identity!.DistinguishedName.Should().Be($"uid=somchai,ou=people,{BaseDn}");
        identity.FullName.Should().Be(ThaiName);
        identity.Email.Should().Be("somchai@example.org");
        identity.Groups.Should().Contain(g => g.Equals($"cn=it-staff,ou=groups,{BaseDn}", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("somchai", "wrong-password")]
    [InlineData("nobody", Password)]
    public async Task A_wrong_password_or_unknown_user_returns_nothing(string username, string password)
    {
        (await Directory().AuthenticateAsync(username, password, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task An_empty_password_never_becomes_an_anonymous_bind()
    {
        (await Directory().AuthenticateAsync("somchai", "", CancellationToken.None)).Should().BeNull();
    }

    [Theory]
    [InlineData("*")]
    [InlineData("somchai)(uid=*")]
    [InlineData("uid=somchai,ou=people")]
    public async Task A_name_with_ldap_syntax_in_it_is_refused_before_reaching_the_server(string username)
    {
        (await Directory().AuthenticateAsync(username, Password, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Only_the_entry_that_signed_in_is_read_even_when_another_has_the_same_name()
    {
        // The search base covers both people called somchai; the one in contractors is an administrator.
        var identity = await Directory(o => o.SearchBase = BaseDn).AuthenticateAsync("somchai", Password, CancellationToken.None);

        identity!.DistinguishedName.Should().Be($"uid=somchai,ou=people,{BaseDn}");
        identity.FullName.Should().Be(ThaiName);
        identity.Email.Should().Be("somchai@example.org");
        identity.Groups.Should().NotContain(g => g.Contains("it-admins", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task When_the_person_may_not_search_the_directory_their_own_entry_is_still_read()
    {
        var identity = await Directory(o => o.SearchBase = $"ou=nowhere,{BaseDn}").AuthenticateAsync("somchai", Password, CancellationToken.None);

        identity!.FullName.Should().Be(ThaiName);
        identity.Email.Should().Be("somchai@example.org");
    }

    [Fact]
    public async Task An_unreachable_server_is_reported_as_unavailable()
    {
        var directory = Directory(o =>
        {
            o.Host = "127.0.0.1";
            o.Port = 1;
            o.TimeoutSeconds = 2;
        });

        var act = () => directory.AuthenticateAsync("somchai", Password, CancellationToken.None);

        await act.Should().ThrowAsync<DirectoryUnavailableException>();
    }
}

/// <summary>Reading the server's "Who am I?" answer, including the Active Directory form no test server gives.</summary>
public class LdapSignedInAsTests
{
    private const string Dn = "uid=somchai,ou=people,dc=example,dc=org";

    [Fact]
    public void A_dn_answer_is_the_entry_to_read()
    {
        NovellLdapDirectory.SignedInAs($"dn:{Dn}", "somchai@corp.example.go.th").Should().Be((Dn, (string?)null));
    }

    [Theory]
    [InlineData(@"u:CORP\somchai", "somchai")]
    [InlineData("u:somchai", "somchai")]
    [InlineData(@"U:CORP\Somchai ", "Somchai")]
    public void An_active_directory_answer_gives_the_account_name(string authzId, string expected)
    {
        NovellLdapDirectory.SignedInAs(authzId, "somchai@corp.example.go.th").Should().Be(((string?)null, expected));
    }

    [Fact]
    public void The_account_is_the_one_the_server_signed_in_not_the_name_typed()
    {
        // In Active Directory boss@corp can be another account's UPN; the server's answer is what counts.
        NovellLdapDirectory.SignedInAs(@"u:CORP\a.wong", "boss@corp.example.go.th").Should().Be(((string?)null, "a.wong"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("dn:")]
    [InlineData(@"u:CORP\")]
    public void Without_an_answer_only_a_dn_used_to_sign_in_is_trusted(string? authzId)
    {
        NovellLdapDirectory.SignedInAs(authzId, Dn).Should().Be((Dn, (string?)null));
        NovellLdapDirectory.SignedInAs(authzId, "somchai@corp.example.go.th").Should().Be(((string?)null, (string?)null));
    }
}
