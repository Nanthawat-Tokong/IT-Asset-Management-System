using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Auth;
using ItAsset.Api.Modules.Auth.Ldap;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ItAsset.Api.Tests.Auth;

/// <summary>Sign-in through the organisation directory, with the directory replaced by a test double.</summary>
[Collection(ApiCollection.Name)]
public class DirectoryLoginTests(ApiFactory factory) : IAsyncLifetime
{
    private readonly FakeDirectory _directory = new();

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private sealed class FakeDirectory : ILdapDirectory
    {
        public Dictionary<string, (string Password, LdapIdentity Identity)> Accounts { get; } = [];

        public bool Down { get; set; }

        public int Calls { get; private set; }

        public Task<LdapIdentity?> AuthenticateAsync(string username, string password, CancellationToken ct)
        {
            Calls++;
            if (Down)
            {
                throw new DirectoryUnavailableException("down");
            }

            return Task.FromResult(Accounts.TryGetValue(username, out var a) && a.Password == password ? a.Identity : null);
        }
    }

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Host(bool mapGroups = true, bool blankGroups = false) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Ldap:Enabled", "true");
            if (mapGroups)
            {
                builder.UseSetting("Ldap:AdminGroups:0", "it-admins");
                builder.UseSetting("Ldap:StaffGroups:0", "CN=IT-Staff,OU=Groups,DC=example,DC=org");
            }
            else if (blankGroups)
            {
                // What docker compose passes when LDAP_ADMIN_GROUP / LDAP_STAFF_GROUP are left empty.
                builder.UseSetting("Ldap:AdminGroups:0", "");
                builder.UseSetting("Ldap:StaffGroups:0", "");
            }

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ILdapDirectory>();
                services.AddSingleton<ILdapDirectory>(_directory);
            });
        });

    private void Account(string username, string password, params string[] groups) =>
        _directory.Accounts[username] = (password, new LdapIdentity(
            $"uid={username},ou=people,dc=example,dc=org", $"นาย {username}", $"{username}@example.org", groups));

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string username, string password) =>
        client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(username, password), ApiJson.Options);

    [Fact]
    public async Task A_first_sign_in_creates_the_account_with_the_role_of_its_directory_group()
    {
        Account("somchai", "Org-pass1", "CN=IT-Staff,OU=Groups,DC=example,DC=org");
        await using var host = Host();

        var response = await LoginAsync(host.CreateClient(), "Somchai", "Org-pass1");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        ((bool)body["user"]!["mustChangePassword"]!).Should().BeFalse();
        ((bool)body["user"]!["isDirectoryAccount"]!).Should().BeTrue();
        var user = await factory.QueryAsync(db => db.Users.Single(u => u.Username == "somchai"));
        user.Role.Should().Be(UserRole.Staff);
        user.AuthProvider.Should().Be(User.DirectoryProvider);
        user.ExternalId.Should().Be("uid=somchai,ou=people,dc=example,dc=org");
        user.FullName.Should().Be("นาย somchai");
        user.Email.Should().Be("somchai@example.org");
    }

    [Fact]
    public async Task The_role_follows_the_directory_group_on_every_sign_in()
    {
        Account("somchai", "Org-pass1", "CN=IT-Staff,OU=Groups,DC=example,DC=org");
        await using var host = Host();
        await LoginAsync(host.CreateClient(), "somchai", "Org-pass1");

        Account("somchai", "Org-pass1", "CN=it-admins,OU=Groups,DC=example,DC=org");
        await LoginAsync(host.CreateClient(), "somchai", "Org-pass1");
        (await factory.QueryAsync(db => db.Users.Single(u => u.Username == "somchai").Role)).Should().Be(UserRole.Admin);

        Account("somchai", "Org-pass1");
        await LoginAsync(host.CreateClient(), "somchai", "Org-pass1");
        (await factory.QueryAsync(db => db.Users.Single(u => u.Username == "somchai").Role)).Should().Be(UserRole.User);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Without_group_mapping_a_new_account_is_a_general_user_and_an_admin_set_role_is_kept(bool blankGroups)
    {
        Account("somchai", "Org-pass1", "CN=IT-Staff,OU=Groups,DC=example,DC=org");
        await using var host = Host(mapGroups: false, blankGroups: blankGroups);
        await LoginAsync(host.CreateClient(), "somchai", "Org-pass1");
        (await factory.QueryAsync(db => db.Users.Single(u => u.Username == "somchai").Role)).Should().Be(UserRole.User);

        await factory.ExecuteAsync(db => db.Users.Where(u => u.Username == "somchai").ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.Staff)));
        await LoginAsync(host.CreateClient(), "somchai", "Org-pass1");

        (await factory.QueryAsync(db => db.Users.Single(u => u.Username == "somchai").Role)).Should().Be(UserRole.Staff);
    }

    [Fact]
    public async Task A_wrong_directory_password_is_refused_and_counts_towards_the_lockout()
    {
        Account("somchai", "Org-pass1");
        await using var host = Host();
        var client = host.CreateClient();
        await LoginAsync(client, "somchai", "Org-pass1");

        for (var i = 0; i < 5; i++)
        {
            (await LoginAsync(client, "somchai", "wrong-pass")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        (await LoginAsync(client, "somchai", "Org-pass1")).StatusCode.Should().NotBe(HttpStatusCode.OK);
        (await factory.QueryAsync(db => db.Users.Single(u => u.Username == "somchai").LockedUntil)).Should().NotBeNull();
    }

    [Fact]
    public async Task A_deactivated_account_stays_out_even_with_a_valid_directory_password()
    {
        Account("somchai", "Org-pass1");
        await using var host = Host();
        await LoginAsync(host.CreateClient(), "somchai", "Org-pass1");
        await factory.ExecuteAsync(db => db.Users.Where(u => u.Username == "somchai").ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false)));

        (await LoginAsync(host.CreateClient(), "somchai", "Org-pass1")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Local_accounts_keep_their_own_password_and_never_ask_the_directory()
    {
        var admin = await factory.CreateUserAsync(UserRole.Admin);
        await using var host = Host();

        (await factory.LoginAsync(host.CreateClient(), admin.Username)).StatusCode.Should().Be(HttpStatusCode.OK);
        _directory.Calls.Should().Be(0);
    }

    [Fact]
    public async Task A_directory_that_is_down_answers_503_and_local_accounts_still_work()
    {
        var admin = await factory.CreateUserAsync(UserRole.Admin);
        _directory.Down = true;
        await using var host = Host();

        (await LoginAsync(host.CreateClient(), "somchai", "Org-pass1")).StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await factory.LoginAsync(host.CreateClient(), admin.Username)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_directory_account_changes_its_password_in_the_directory_not_here()
    {
        Account("somchai", "Org-pass1");
        await using var host = Host();
        var client = host.CreateClient();
        var token = (string)JsonNode.Parse(await (await LoginAsync(client, "somchai", "Org-pass1")).Content.ReadAsStringAsync())!["accessToken"]!;
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var change = await client.PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest("Org-pass1", "New-pass-123"), ApiJson.Options);

        change.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await change.ReadProblemAsync()).Detail.Should().Contain("องค์กร");
    }

    [Fact]
    public async Task An_administrator_cannot_reset_the_password_of_a_directory_account()
    {
        Account("somchai", "Org-pass1");
        await using var host = Host();
        await LoginAsync(host.CreateClient(), "somchai", "Org-pass1");
        var id = await factory.QueryAsync(db => db.Users.Single(u => u.Username == "somchai").Id);
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        var reset = await admin.PostAsJsonAsync($"/api/v1/users/{id}/reset-password", new ResetPasswordRequest("Temp-pass-123"), ApiJson.Options);

        reset.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task The_user_list_marks_directory_accounts()
    {
        Account("somchai", "Org-pass1");
        await using var host = Host();
        await LoginAsync(host.CreateClient(), "somchai", "Org-pass1");
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        var users = JsonNode.Parse(await admin.GetStringAsync("/api/v1/users?pageSize=50"))!["items"]!.AsArray();

        users.Single(u => (string)u!["username"]! == "somchai")!["isDirectoryAccount"]!.GetValue<bool>().Should().BeTrue();
        users.Where(u => (string)u!["username"]! != "somchai").Should().OnlyContain(u => !u!["isDirectoryAccount"]!.GetValue<bool>());
    }

    [Fact]
    public async Task A_directory_session_ends_after_its_hours_so_directory_changes_take_effect()
    {
        Account("somchai", "Org-pass1");
        var local = await factory.CreateUserAsync(UserRole.Staff);
        await using var host = Host();
        var directoryLogin = await LoginAsync(host.CreateClient(), "somchai", "Org-pass1");
        var localLogin = await factory.LoginAsync(host.CreateClient(), local.Username);
        var directoryToken = ApiFactory.RefreshCookieOf(directoryLogin);
        var localToken = ApiFactory.RefreshCookieOf(localLogin);

        // Refreshing keeps a session alive, but never past the directory session limit (12 hours by default).
        factory.Clock.Now = factory.Clock.Now.AddHours(6);
        var refreshed = await factory.RefreshAsync(directoryToken);
        refreshed.StatusCode.Should().Be(HttpStatusCode.OK);
        directoryToken = ApiFactory.RefreshCookieOf(refreshed);
        factory.Clock.Now = factory.Clock.Now.AddHours(7);

        (await factory.RefreshAsync(directoryToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await factory.RefreshAsync(localToken)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("721")]
    public void A_session_limit_outside_1_to_720_hours_stops_the_api_from_starting(string hours)
    {
        using var host = factory.WithWebHostBuilder(builder => builder.UseSetting("Ldap:SessionHours", hours));

        var start = () => host.CreateClient();

        start.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>().WithMessage("*Ldap:SessionHours*");
    }

    [Fact]
    public async Task With_the_directory_off_nothing_changes()
    {
        Account("somchai", "Org-pass1");

        (await LoginAsync(factory.CreateClient(), "somchai", "Org-pass1")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        _directory.Calls.Should().Be(0);
    }
}
