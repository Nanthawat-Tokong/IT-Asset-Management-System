using Microsoft.AspNetCore.HttpOverrides;

namespace ItAsset.Api.Infrastructure.Http;

/// <summary>
/// Behind the HTTPS proxy, takes the client address (for the login limit, audit log and request log) and the scheme
/// from X-Forwarded-For / X-Forwarded-Proto. Only requests arriving from ForwardedHeaders:KnownNetworks are trusted;
/// with none configured the headers are ignored, so a client talking to the API directly cannot fake its address.
/// </summary>
public static class ForwardedHeadersSetup
{
    public const string Section = "ForwardedHeaders";

    public static WebApplication UseTrustedForwardedHeaders(this WebApplication app)
    {
        var networks = app.Configuration.GetSection($"{Section}:KnownNetworks").Get<string[]>() ?? [];
        if (networks.Length == 0)
        {
            return app;
        }

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            // One proxy in front: only its own entry is believed, never addresses a client prepended itself.
            ForwardLimit = 1,
        };
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (var network in networks)
        {
            // An invalid value stops the start-up instead of silently trusting nothing (or everything).
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        }

        app.UseForwardedHeaders(options);
        return app;
    }
}
