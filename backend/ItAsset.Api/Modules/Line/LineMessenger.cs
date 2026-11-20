using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace ItAsset.Api.Modules.Line;

/// <summary>LINE Messaging API (an official account of the organisation). Off unless <see cref="Enabled"/>.</summary>
public sealed class LineOptions
{
    public const string Section = "Line";

    public bool Enabled { get; set; }

    /// <summary>Long-lived channel access token: a secret, set through the environment only.</summary>
    public string ChannelAccessToken { get; set; } = "";

    /// <summary>Channel secret that signs every webhook call: a secret, set through the environment only.</summary>
    public string ChannelSecret { get; set; } = "";

    /// <summary>The official account's ID (for example @itasset), shown so people can add it as a friend.</summary>
    public string AccountId { get; set; } = "";

    public string ApiBaseUrl { get; set; } = "https://api.line.me";
}

public sealed class LineDeliveryException(string message, Exception? inner = null) : Exception(message, inner);

public interface ILineMessenger
{
    Task PushAsync(string lineUserId, string text, CancellationToken ct);
}

public sealed class LineMessenger(HttpClient http, IOptions<LineOptions> options, ILogger<LineMessenger> logger) : ILineMessenger
{
    /// <summary>LINE refuses a text message longer than this.</summary>
    public const int MaxTextLength = 5000;

    public async Task PushAsync(string lineUserId, string text, CancellationToken ct)
    {
        if (text.Length > MaxTextLength)
        {
            text = text[..(MaxTextLength - 1)] + "…";
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "/v2/bot/message/push")
        {
            Content = JsonContent.Create(new { to = lineUserId, messages = new[] { new { type = "text", text } } }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Value.ChannelAccessToken);

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new LineDeliveryException("LINE could not be reached", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                // The body explains the refusal (bad token, blocked by the user...) and holds no secret.
                var detail = await response.Content.ReadAsStringAsync(ct);
                logger.LogWarning("LINE push refused: {Status} {Detail}", (int)response.StatusCode, detail.Length > 300 ? detail[..300] : detail);
                throw new LineDeliveryException($"LINE refused the message ({(int)response.StatusCode})");
            }
        }
    }
}
