using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Auth;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Auth;

[Collection(ApiCollection.Name)]
public class RefreshTests(ApiFactory factory) : IAsyncLifetime
{
    private readonly HttpClient _client = factory.CreateApiClient();

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<(User User, string Token)> LoginAsync()
    {
        var user = await factory.CreateUserAsync(UserRole.Staff);
        var response = await factory.LoginAsync(_client, user.Username);
        return (user, ApiFactory.RefreshCookieOf(response));
    }

    [Fact]
    public async Task Refresh_with_valid_cookie_returns_new_token_and_rotates()
    {
        var (user, token) = await LoginAsync();

        var response = await factory.RefreshAsync(token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.ReadJsonAsync<AuthResponse>();
        body.User.Id.Should().Be(user.Id);
        body.AccessToken.Should().NotBeNullOrEmpty();
        ApiFactory.RefreshCookieOf(response).Should().NotBe(token);

        var rows = await factory.QueryAsync(db => db.RefreshTokens.AsNoTracking().Where(t => t.UserId == user.Id).ToList());
        rows.Should().HaveCount(2);
        var old = rows.Single(t => t.RevokedAt != null);
        var replacement = rows.Single(t => t.RevokedAt == null);
        old.ReplacedById.Should().Be(replacement.Id);
    }

    [Fact]
    public async Task Refresh_without_cookie_returns_401()
    {
        var response = await factory.CreateCookielessClient().PostAsync("/api/v1/auth/refresh", null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.Unauthenticated);
    }

    [Fact]
    public async Task Refresh_with_unknown_token_returns_401()
    {
        (await factory.RefreshAsync("not-a-real-token")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_with_expired_token_returns_401()
    {
        var (_, token) = await LoginAsync();
        factory.Clock.Advance(TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1));

        (await factory.RefreshAsync(token)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Failed_refresh_clears_the_cookie()
    {
        var response = await factory.RefreshAsync("not-a-real-token");

        ApiFactory.RefreshCookieHeaderOf(response).ToLowerInvariant().Should().Contain("expires=thu, 01 jan 1970");
    }

    [Fact]
    public async Task Reusing_rotated_token_revokes_all_user_tokens()
    {
        var (_, tokenA) = await LoginAsync();
        var tokenB = ApiFactory.RefreshCookieOf(await factory.RefreshAsync(tokenA));

        (await factory.RefreshAsync(tokenA)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await factory.RefreshAsync(tokenB)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Token_revoked_by_a_password_change_does_not_end_the_new_session()
    {
        var user = await factory.CreateUserAsync(UserRole.Staff);
        var otherDevice = ApiFactory.RefreshCookieOf(await factory.LoginAsync(factory.CreateApiClient(), user.Username));
        var client = await factory.CreateClientForAsync(user);
        var changed = await client.PostAsJsonAsync(
            "/api/v1/auth/change-password",
            new ChangePasswordRequest(ApiFactory.DefaultPassword, "N3w-Passw0rd"),
            ApiJson.Options);

        (await factory.RefreshAsync(otherDevice)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await factory.RefreshAsync(ApiFactory.RefreshCookieOf(changed))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Token_ended_by_logout_does_not_end_other_sessions()
    {
        var (user, loggedOut) = await LoginAsync();
        var otherDevice = ApiFactory.RefreshCookieOf(await factory.LoginAsync(factory.CreateApiClient(), user.Username));
        await factory.PostWithRefreshCookieAsync("/api/v1/auth/logout", loggedOut);

        (await factory.RefreshAsync(loggedOut)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await factory.RefreshAsync(otherDevice)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Parallel_refresh_with_one_token_issues_at_most_one_session()
    {
        var (user, token) = await LoginAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => factory.RefreshAsync(token)));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).Should().BeLessThanOrEqualTo(1);
        var active = await factory.QueryAsync(db => db.RefreshTokens.AsNoTracking().Count(t => t.UserId == user.Id && t.RevokedAt == null));
        active.Should().BeLessThanOrEqualTo(1);
    }

    [Fact]
    public async Task Inactive_user_cannot_refresh()
    {
        var (user, token) = await LoginAsync();
        await factory.ExecuteAsync(async db =>
        {
            var row = await db.Users.SingleAsync(u => u.Id == user.Id);
            row.IsActive = false;
            await db.SaveChangesAsync();
        });

        (await factory.RefreshAsync(token)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var active = await factory.QueryAsync(db => db.RefreshTokens.AsNoTracking().Count(t => t.UserId == user.Id && t.RevokedAt == null));
        active.Should().Be(0);
    }

    [Fact]
    public async Task Logout_revokes_token_and_clears_cookie()
    {
        var (_, token) = await LoginAsync();

        var logout = await factory.PostWithRefreshCookieAsync("/api/v1/auth/logout", token);

        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);
        ApiFactory.RefreshCookieHeaderOf(logout).ToLowerInvariant().Should().Contain("expires=thu, 01 jan 1970");
        (await factory.RefreshAsync(token)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
