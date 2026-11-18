using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Auth;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;

namespace ItAsset.Api.Tests.Auth;

[Collection(ApiCollection.Name)]
public class RateLimitTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Login_beyond_limit_returns_429()
    {
        await using var host = factory.WithWebHostBuilder(builder => builder.UseSetting("RateLimit:LoginPermitPerMinute", "3"));
        var client = host.CreateClient();
        var request = new LoginRequest("nobody", "Wrong-pass1");

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var allowed = await client.PostAsJsonAsync("/api/v1/auth/login", request, ApiJson.Options);
            allowed.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        var rejected = await client.PostAsJsonAsync("/api/v1/auth/login", request, ApiJson.Options);

        rejected.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await rejected.ReadProblemAsync()).Detail.Should().Be(Messages.RateLimited);
    }
}
