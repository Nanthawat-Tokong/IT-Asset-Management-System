using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ItAsset.Api.Modules.Line;

public sealed record LineStatusDto(bool Enabled, bool Linked, string? AccountId);

public sealed record LineLinkCodeDto(string Code, DateTimeOffset ExpiresAt);

/// <summary>
/// Links a person's LINE account: the app shows a one-time code, the person sends it to the official account, and
/// LINE's signed webhook tells which LINE user sent it. 8 characters from 32 give 10^12 codes for 10 minutes, so a
/// stranger cannot guess one in time.
/// </summary>
public sealed class LineLinkService(
    AppDbContext db, StaffGuard guard, IOptions<LineOptions> options, ILineMessenger messenger, TimeProvider timeProvider,
    ILogger<LineLinkService> logger)
{
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int CodeLength = 8;
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);

    public async Task<LineStatusDto> StatusAsync(CancellationToken ct)
    {
        var user = await guard.RequireActiveUserAsync(ct);
        var o = options.Value;
        return new LineStatusDto(o.Enabled, o.Enabled && user.LineUserId is not null, o.Enabled ? o.AccountId : null);
    }

    public async Task<LineLinkCodeDto> NewCodeAsync(CancellationToken ct)
    {
        if (!options.Value.Enabled)
        {
            throw new DomainException("ยังไม่ได้เปิดใช้การแจ้งเตือนผ่าน LINE");
        }

        var userId = (await guard.RequireActiveUserAsync(ct)).Id;
        var code = new string(RandomNumberGenerator.GetItems(Alphabet.AsSpan(), CodeLength));
        var expiresAt = timeProvider.GetUtcNow() + CodeLifetime;
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.LineLinkCode, code)
            .SetProperty(u => u.LineLinkCodeExpiresAt, expiresAt), ct);
        return new LineLinkCodeDto($"{code[..4]}-{code[4..]}", expiresAt);
    }

    public async Task UnlinkAsync(CancellationToken ct)
    {
        var userId = (await guard.RequireActiveUserAsync(ct)).Id;
        var user = await db.Users.SingleAsync(u => u.Id == userId, ct);
        user.LineUserId = null;
        user.LineLinkCode = null;
        user.LineLinkCodeExpiresAt = null;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>True when the body really comes from LINE: Base64(HMAC-SHA256(channel secret, body)).</summary>
    public bool IsSignedByLine(string body, string? signature)
    {
        if (string.IsNullOrEmpty(signature) || string.IsNullOrEmpty(options.Value.ChannelSecret))
        {
            return false;
        }

        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(options.Value.ChannelSecret), Encoding.UTF8.GetBytes(body));
        Span<byte> given = stackalloc byte[64];
        return Convert.TryFromBase64String(signature, given, out var length)
            && CryptographicOperations.FixedTimeEquals(expected, given[..length]);
    }

    /// <summary>Handles the text messages in a webhook call; anything else (follows, stickers...) is ignored.</summary>
    public async Task HandleWebhookAsync(string body, CancellationToken ct)
    {
        using var document = JsonDocument.Parse(body);
        if (!document.RootElement.TryGetProperty("events", out var events) || events.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var e in events.EnumerateArray())
        {
            if (Text(e, "type") == "message"
                && e.TryGetProperty("message", out var message) && Text(message, "type") == "text"
                && e.TryGetProperty("source", out var source) && Text(source, "userId") is { Length: > 0 and <= 64 } lineUserId
                && Normalize(Text(message, "text")) is { } code)
            {
                await LinkAsync(code, lineUserId, ct);
            }
        }
    }

    private async Task LinkAsync(string code, string lineUserId, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await db.Users.SingleOrDefaultAsync(u => u.LineLinkCode == code && u.LineLinkCodeExpiresAt > now && u.IsActive, ct);
        if (user is null)
        {
            return;
        }

        // One LINE account receives one person's alerts: linking it here unlinks it everywhere else.
        foreach (var previous in await db.Users.Where(u => u.LineUserId == lineUserId && u.Id != user.Id).ToListAsync(ct))
        {
            previous.LineUserId = null;
        }

        await db.SaveChangesAsync(ct);
        user.LineUserId = lineUserId;
        user.LineLinkCode = null;
        user.LineLinkCodeExpiresAt = null;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        try
        {
            await messenger.PushAsync(lineUserId, $"เชื่อมบัญชี LINE กับ {user.FullName} ในระบบทรัพย์สิน IT แล้ว จะได้รับการแจ้งเตือนประจำวันที่นี่", ct);
        }
        catch (LineDeliveryException ex)
        {
            logger.LogWarning(ex, "LINE linked for user {UserId} but the confirmation was not delivered", user.Id);
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>The code as stored, from however it was typed (case, spaces, dash); null if it cannot be one.</summary>
    private static string? Normalize(string? text)
    {
        if (text is null || text.Length > 40)
        {
            return null;
        }

        var code = new string(text.Where(c => !char.IsWhiteSpace(c) && c != '-').Select(char.ToUpperInvariant).ToArray());
        return code.Length == CodeLength && code.All(c => Alphabet.Contains(c)) ? code : null;
    }
}
