using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Modules.Auth;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;

namespace ItAsset.Api.Tests.Auth;

[Collection(ApiCollection.Name)]
public class LoginTests(ApiFactory factory) : IAsyncLifetime
{
    private const string WrongPassword = "Wrong-pass1";

    private readonly HttpClient _client = factory.CreateApiClient();

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private Task<HttpResponseMessage> LoginAsync(string username, string password = ApiFactory.DefaultPassword) =>
        factory.LoginAsync(_client, username, password);

    [Fact]
    public async Task Login_with_valid_credentials_returns_token_user_and_refresh_cookie()
    {
        var user = await factory.CreateUserAsync(UserRole.Admin);

        var response = await LoginAsync(user.Username);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.ReadJsonAsync<AuthResponse>();
        body.User.Id.Should().Be(user.Id);
        body.User.Role.Should().Be(UserRole.Admin);
        body.User.IsDirectoryAccount.Should().BeFalse();
        body.AccessToken.Should().NotBeNullOrEmpty();
        body.ExpiresAt.Should().Be(factory.Clock.Now.AddMinutes(15));

        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("itasset_rt=")).ToLowerInvariant();
        cookie.Should().Contain("httponly").And.Contain("secure").And.Contain("samesite=strict").And.Contain("path=/api/v1/auth");
    }

    [Fact]
    public async Task Refresh_token_is_stored_only_as_a_hash()
    {
        var user = await factory.CreateUserAsync(UserRole.User);

        var response = await LoginAsync(user.Username);

        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("itasset_rt="));
        var token = cookie["itasset_rt=".Length..cookie.IndexOf(';')];
        var stored = await factory.QueryAsync(db => db.RefreshTokens.Single(t => t.UserId == user.Id));
        stored.TokenHash.Should().HaveLength(64).And.NotBe(token);
        stored.ExpiresAt.Should().Be(factory.Clock.Now.AddDays(7));
    }

    [Fact]
    public async Task Login_username_is_trimmed_and_case_insensitive()
    {
        await factory.CreateUserAsync(UserRole.Staff, "staff1");

        var response = await LoginAsync("  STAFF1 ");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Wrong_password_returns_401_generic_message()
    {
        var user = await factory.CreateUserAsync(UserRole.User);

        var response = await LoginAsync(user.Username, WrongPassword);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var problem = await response.ReadProblemAsync();
        problem.Detail.Should().Be(Messages.InvalidCredentials);
        problem.TraceId.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Unknown_user_returns_same_401_message()
    {
        var response = await LoginAsync("nobody", WrongPassword);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.InvalidCredentials);
    }

    [Fact]
    public async Task Inactive_user_returns_401()
    {
        var user = await factory.CreateUserAsync(UserRole.User, isActive: false);

        var response = await LoginAsync(user.Username);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.InvalidCredentials);
    }

    [Fact]
    public async Task Fifth_wrong_password_locks_account_for_15_minutes()
    {
        var user = await factory.CreateUserAsync(UserRole.User);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            (await LoginAsync(user.Username, WrongPassword)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        var locked = await LoginAsync(user.Username);
        locked.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await locked.ReadProblemAsync()).Detail.Should().Be(Messages.AccountLocked);

        factory.Clock.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(1));

        (await LoginAsync(user.Username)).StatusCode.Should().Be(HttpStatusCode.OK);
        var stored = await factory.FindUserAsync(user.Id);
        stored.FailedLoginCount.Should().Be(0);
        stored.LockedUntil.Should().BeNull();
    }

    [Fact]
    public async Task Parallel_wrong_passwords_all_count_towards_the_lock()
    {
        var user = await factory.CreateUserAsync(UserRole.User);

        await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => factory.LoginAsync(factory.CreateApiClient(), user.Username, WrongPassword)));

        (await factory.FindUserAsync(user.Id)).LockedUntil.Should().NotBeNull();
    }

    [Fact]
    public async Task Successful_login_resets_failed_count()
    {
        var user = await factory.CreateUserAsync(UserRole.User);
        await LoginAsync(user.Username, WrongPassword);
        await LoginAsync(user.Username, WrongPassword);
        (await factory.FindUserAsync(user.Id)).FailedLoginCount.Should().Be(2);

        await LoginAsync(user.Username);

        (await factory.FindUserAsync(user.Id)).FailedLoginCount.Should().Be(0);
    }

    [Fact]
    public async Task Login_writes_LOGIN_SUCCESS_and_LOGIN_FAILED_audit()
    {
        var user = await factory.CreateUserAsync(UserRole.User);

        await LoginAsync("nobody", WrongPassword);
        await LoginAsync(user.Username);

        var failed = await factory.QueryAsync(db => db.AuditLogs.Single(a => a.Action == AuditAction.LoginFailed));
        failed.UserId.Should().BeNull();
        JsonNode.Parse(failed.After!)!["username"]!.GetValue<string>().Should().Be("nobody");
        var success = await factory.QueryAsync(db => db.AuditLogs.Single(a => a.Action == AuditAction.LoginSuccess));
        success.UserId.Should().Be(user.Id);
    }

    [Fact]
    public async Task Failed_login_audit_never_contains_the_password()
    {
        var user = await factory.CreateUserAsync(UserRole.User);

        await LoginAsync(user.Username, WrongPassword);

        var failed = await factory.QueryAsync(db => db.AuditLogs.Single(a => a.Action == AuditAction.LoginFailed));
        failed.UserId.Should().Be(user.Id);
        failed.After.Should().NotContain(WrongPassword);
    }

    [Fact]
    public async Task Access_token_expires_after_15_minutes()
    {
        var user = await factory.CreateUserAsync(UserRole.Staff);
        var login = await (await LoginAsync(user.Username)).ReadJsonAsync<AuthResponse>();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);

        var me = await _client.GetAsync("/api/v1/auth/me");
        me.StatusCode.Should().Be(HttpStatusCode.OK);
        (await me.ReadJsonAsync<AuthUserDto>()).Username.Should().Be(user.Username);

        factory.Clock.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(31));

        (await _client.GetAsync("/api/v1/auth/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Request_without_token_returns_401_problem()
    {
        var response = await _client.GetAsync("/api/v1/auth/me");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.Unauthenticated);
    }

    [Fact]
    public async Task Empty_username_returns_400_with_field_error()
    {
        var response = await LoginAsync("   ", WrongPassword);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey("username");
    }
}
