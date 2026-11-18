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
public class ChangePasswordTests(ApiFactory factory) : IAsyncLifetime
{
    private const string NewPassword = "N3w-Passw0rd";

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static Task<HttpResponseMessage> ChangeAsync(HttpClient client, string current, string next) =>
        client.PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest(current, next), ApiJson.Options);

    [Fact]
    public async Task Change_password_returns_new_session_and_revokes_old_tokens()
    {
        var user = await factory.CreateUserAsync(UserRole.User, mustChangePassword: true);
        var loginClient = factory.CreateApiClient();
        var oldToken = ApiFactory.RefreshCookieOf(await factory.LoginAsync(loginClient, user.Username));
        var client = await factory.CreateClientForAsync(user);

        var response = await ChangeAsync(client, ApiFactory.DefaultPassword, NewPassword);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.ReadJsonAsync<AuthResponse>()).User.MustChangePassword.Should().BeFalse();
        // New token first: replaying a revoked token ends every session of the user, by design.
        (await factory.RefreshAsync(ApiFactory.RefreshCookieOf(response))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.RefreshAsync(oldToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await factory.LoginAsync(factory.CreateApiClient(), user.Username, NewPassword)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.LoginAsync(factory.CreateApiClient(), user.Username)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Deactivated_user_cannot_change_password_or_get_a_new_session()
    {
        var user = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(user);
        await factory.ExecuteAsync(async db =>
        {
            var row = await db.Users.SingleAsync(u => u.Id == user.Id);
            row.IsActive = false;
            await db.SaveChangesAsync();
        });

        var response = await ChangeAsync(client, ApiFactory.DefaultPassword, NewPassword);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.Unauthenticated);
        ApiFactory.RefreshCookieHeaderOf(response).ToLowerInvariant().Should().Contain("expires=thu, 01 jan 1970");
        (await factory.FindUserAsync(user.Id)).PasswordHash.Should().Be(user.PasswordHash);
        var activeTokens = await factory.QueryAsync(db => db.RefreshTokens.AsNoTracking().Count(t => t.UserId == user.Id && t.RevokedAt == null));
        activeTokens.Should().Be(0);
    }

    [Fact]
    public async Task Change_password_requires_sign_in()
    {
        var response = await ChangeAsync(factory.CreateApiClient(), ApiFactory.DefaultPassword, NewPassword);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Wrong_current_password_returns_400()
    {
        var client = await factory.CreateClientAsAsync(UserRole.User);

        var response = await ChangeAsync(client, "Not-my-password", NewPassword);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors!["currentPassword"].Should().Equal("รหัสผ่านปัจจุบันไม่ถูกต้อง");
    }

    [Fact]
    public async Task Same_new_password_returns_400()
    {
        var client = await factory.CreateClientAsAsync(UserRole.User);

        var response = await ChangeAsync(client, ApiFactory.DefaultPassword, ApiFactory.DefaultPassword);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors!["newPassword"].Should().Equal("รหัสผ่านใหม่ต้องไม่ซ้ำกับรหัสผ่านเดิม");
    }

    [Fact]
    public async Task Short_new_password_returns_400()
    {
        var client = await factory.CreateClientAsAsync(UserRole.User);

        var response = await ChangeAsync(client, ApiFactory.DefaultPassword, "1234567");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey("newPassword");
    }

    [Fact]
    public async Task New_password_longer_than_bcrypt_can_hash_returns_400()
    {
        var client = await factory.CreateClientAsAsync(UserRole.User);

        var response = await ChangeAsync(client, ApiFactory.DefaultPassword, new string('ก', 25));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey("newPassword");
    }
}
