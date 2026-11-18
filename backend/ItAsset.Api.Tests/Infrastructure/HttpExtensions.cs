using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Http;

namespace ItAsset.Api.Tests.Infrastructure;

public sealed record ProblemBody(
    int Status,
    string? Title,
    string? Detail,
    string? TraceId,
    Dictionary<string, string[]>? Errors,
    string? Code);

public static class HttpExtensions
{
    public static async Task<T> ReadJsonAsync<T>(this HttpResponseMessage response)
    {
        var value = await response.Content.ReadFromJsonAsync<T>(ApiJson.Options);
        return value ?? throw new InvalidOperationException($"Empty JSON body (HTTP {(int)response.StatusCode}).");
    }

    public static Task<ProblemBody> ReadProblemAsync(this HttpResponseMessage response) =>
        response.ReadJsonAsync<ProblemBody>();
}
