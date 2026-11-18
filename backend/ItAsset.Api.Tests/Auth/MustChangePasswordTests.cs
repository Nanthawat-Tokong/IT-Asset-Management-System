using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Auth;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;

namespace ItAsset.Api.Tests.Auth;

[Collection(ApiCollection.Name)]
public class MustChangePasswordTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task User_flagged_for_change_gets_403_outside_auth()
    {
        var user = await factory.CreateUserAsync(UserRole.Staff, mustChangePassword: true);
        var client = await factory.CreateClientForAsync(user);

        var blocked = await client.GetAsync("/api/v1/users/lookup");

        blocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var problem = await blocked.ReadProblemAsync();
        problem.Code.Should().Be("PASSWORD_CHANGE_REQUIRED");
        problem.Detail.Should().Be(Messages.PasswordChangeRequired);
        problem.TraceId.Should().NotBeNullOrWhiteSpace();

        (await client.GetAsync("/api/v1/auth/me")).StatusCode.Should().Be(HttpStatusCode.OK);

        var change = await client.PostAsJsonAsync(
            "/api/v1/auth/change-password",
            new ChangePasswordRequest(ApiFactory.DefaultPassword, "N3w-Passw0rd"),
            ApiJson.Options);
        change.StatusCode.Should().Be(HttpStatusCode.OK);
        var session = await change.ReadJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

        (await client.GetAsync("/api/v1/users/lookup")).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
