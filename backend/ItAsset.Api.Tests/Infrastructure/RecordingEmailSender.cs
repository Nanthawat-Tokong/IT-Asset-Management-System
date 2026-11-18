using ItAsset.Api.Modules.Alerts;

namespace ItAsset.Api.Tests.Infrastructure;

/// <summary>Test double: nothing leaves the process.</summary>
public sealed class RecordingEmailSender : IEmailSender
{
    public List<(string To, string Subject, string Body)> Sent { get; } = [];

    public bool Fail { get; set; }

    public Task SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        if (Fail)
        {
            throw new InvalidOperationException("smtp down");
        }

        Sent.Add((to, subject, body));
        return Task.CompletedTask;
    }

    public void Reset()
    {
        Sent.Clear();
        Fail = false;
    }
}
