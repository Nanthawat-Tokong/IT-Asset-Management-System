using ItAsset.Api.Modules.Line;

namespace ItAsset.Api.Tests.Infrastructure;

/// <summary>Test double for the LINE Messaging API: nothing leaves the process.</summary>
public sealed class RecordingLineMessenger : ILineMessenger
{
    public List<(string To, string Text)> Sent { get; } = [];

    public bool Fail { get; set; }

    public Task PushAsync(string lineUserId, string text, CancellationToken ct)
    {
        if (Fail)
        {
            throw new LineDeliveryException("line down");
        }

        Sent.Add((lineUserId, text));
        return Task.CompletedTask;
    }

    public void Reset()
    {
        Sent.Clear();
        Fail = false;
    }
}
