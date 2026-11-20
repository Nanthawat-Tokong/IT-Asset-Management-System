using ItAsset.Api.Modules.Alerts;

namespace ItAsset.Api.Tests.Infrastructure;

/// <summary>Test double: nothing leaves the process.</summary>
public sealed class RecordingEmailSender : IEmailSender
{
    public List<(string To, string Subject, string Body)> Sent { get; } = [];

    public bool Fail { get; set; }

    /// <summary>Runs while a send is in progress, so a test can look at what is stored at that moment.</summary>
    public Func<Task>? OnSend { get; set; }

    public async Task SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        if (OnSend is { } hook)
        {
            await hook();
        }

        if (Fail)
        {
            throw new InvalidOperationException("smtp down");
        }

        Sent.Add((to, subject, body));
    }

    public void Reset()
    {
        Sent.Clear();
        Fail = false;
        OnSend = null;
    }
}
