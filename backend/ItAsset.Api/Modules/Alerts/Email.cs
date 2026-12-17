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

    /// <summary>Turn on for a real mail server. STARTTLS only (e.g. port 587); implicit TLS on 465 is not supported. MailHog in development does not speak TLS.</summary>
    public bool EnableSsl { get; set; }

    /// <summary>Optional login. Supply the password through an environment variable or secret store, never a committed file.</summary>
    public string? Username { get; set; }
    public string? Password { get; set; }
}

public sealed class SmtpEmailSender(IOptions<SmtpOptions> options) : IEmailSender
{
    public static void Configure(SmtpClient client, SmtpOptions o)
    {
        client.Host = o.Host;
        client.Port = o.Port;
        client.EnableSsl = o.EnableSsl;
        if (!string.IsNullOrEmpty(o.Username))
        {
            if (!o.EnableSsl)
            {
                throw new InvalidOperationException("Smtp:Username is set but Smtp:EnableSsl is false; refusing to send a login without TLS (use STARTTLS, usually port 587).");
            }

            client.Credentials = new System.Net.NetworkCredential(o.Username, o.Password);
        }
    }

    public async Task SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        var o = options.Value;
        using var client = new SmtpClient();
        Configure(client, o);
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
