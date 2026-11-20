using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Auth;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace ItAsset.Api.Tests.Auth;

/// <summary>
/// Behind the HTTPS proxy every request comes from the proxy's address. The real client address is taken from
/// X-Forwarded-For only when the request comes from a configured proxy network, so the login limit applies per
/// client and nobody can dodge it by sending the header straight to the API.
/// </summary>
[Collection(ApiCollection.Name)]
public class ForwardedHeadersTests(ApiFactory factory) : IAsyncLifetime
{
    private const string ProxyNetwork = "172.30.0.0/24";

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>The test server has no socket, so the connection's address is set the way the proxy's would be.</summary>
    private sealed class FromAddress(string address) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(address);
                return nextMiddleware(context);
            });
            next(app);
        };
    }

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Host(string remoteAddress, string? trustedNetwork) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimit:LoginPermitPerMinute", "2");
            if (trustedNetwork is not null)
            {
                builder.UseSetting("ForwardedHeaders:KnownNetworks:0", trustedNetwork);
            }

            builder.ConfigureServices(services => services.AddSingleton<IStartupFilter>(new FromAddress(remoteAddress)));
        });

    private static async Task<HttpStatusCode> LoginFromAsync(HttpClient client, string clientAddress)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new LoginRequest("nobody", "Wrong-pass1"), options: ApiJson.Options),
        };
        request.Headers.Add("X-Forwarded-For", clientAddress);
        return (await client.SendAsync(request)).StatusCode;
    }

    [Fact]
    public async Task Behind_a_trusted_proxy_each_client_has_its_own_login_limit()
    {
        await using var host = Host("172.30.0.5", ProxyNetwork);
        var client = host.CreateClient();

        await LoginFromAsync(client, "203.0.113.1");
        await LoginFromAsync(client, "203.0.113.1");
        (await LoginFromAsync(client, "203.0.113.1")).Should().Be(HttpStatusCode.TooManyRequests);

        (await LoginFromAsync(client, "203.0.113.2")).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Without_a_configured_proxy_the_header_is_ignored()
    {
        await using var host = Host("172.30.0.5", trustedNetwork: null);
        var client = host.CreateClient();

        await LoginFromAsync(client, "203.0.113.1");
        await LoginFromAsync(client, "203.0.113.2");

        (await LoginFromAsync(client, "203.0.113.3")).Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task A_header_from_outside_the_proxy_network_is_ignored()
    {
        await using var host = Host("10.9.9.9", ProxyNetwork);
        var client = host.CreateClient();

        await LoginFromAsync(client, "203.0.113.1");
        await LoginFromAsync(client, "203.0.113.2");

        (await LoginFromAsync(client, "203.0.113.3")).Should().Be(HttpStatusCode.TooManyRequests);
    }
}
