using System.Net.Mail;
using Microsoft.Extensions.Options;

namespace ItAsset.Api.Modules.Alerts;

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken ct);
}

public sealed class SmtpOptions
{
    public const string Section = "Smtp";

    /// <summary>Empty = email is only logged. Development points this at MailHog; never at a real mail server from tests.</summary>
    public string Host { get; set; } = "";
    public int Port { get; set; } = 1025;
    public string From { get; set; } = "itasset@localhost";
}

public sealed class SmtpEmailSender(IOptions<SmtpOptions> options) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        var o = options.Value;
        using var client = new SmtpClient(o.Host, o.Port);
        using var message = new MailMessage(o.From, to, subject, body)
        {
            SubjectEncoding = System.Text.Encoding.UTF8,
            BodyEncoding = System.Text.Encoding.UTF8,
        };
        await client.SendMailAsync(message, ct);
    }
}

/// <summary>Used when no SMTP host is configured: the digest is logged and counted as sent.</summary>
public sealed class LogOnlyEmailSender(ILogger<LogOnlyEmailSender> logger) : IEmailSender
{
    public Task SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        logger.LogInformation("Email not sent (no SMTP host configured): {Subject} for a recipient", subject);
        return Task.CompletedTask;
    }
}
