namespace ItAsset.Api.Tests.Infrastructure;

/// <summary>Stands in for report-service: records every request and answers as the test says.</summary>
public sealed class FakeReportHandler : HttpMessageHandler
{
    public List<(string Body, string? Token, string Path)> Requests { get; } = [];

    public Func<HttpRequestMessage, Task<HttpResponseMessage>> Respond { get; set; } = DefaultResponse;

    private static Task<HttpResponseMessage> DefaultResponse(HttpRequestMessage _) =>
        Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new ByteArrayContent("%PDF-fake"u8.ToArray()) { Headers = { ContentType = new("application/pdf") } },
        });

    public void Reset()
    {
        Requests.Clear();
        Respond = DefaultResponse;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((body, request.Headers.TryGetValues("X-Report-Token", out var t) ? t.Single() : null, request.RequestUri!.AbsolutePath));
        return await Respond(request);
    }
}
