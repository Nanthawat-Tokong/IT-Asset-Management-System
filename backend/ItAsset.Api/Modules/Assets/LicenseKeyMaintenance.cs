using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Security;
using ItAsset.Api.Modules.Assets.Qr;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Assets;

public sealed class LicenseKeyBackupException(string message) : Exception(message);

/// <summary>What must match between a database and its restored backup.</summary>
public sealed record LicenseKeyDatabaseFacts(int Assets, int PlainTextKeys, int EncryptedKeys, int Users, int AuditRows, string KeysChecksum);

/// <summary>Proof that a backup of the current data was restored and compared. Holds no key.</summary>
public sealed record LicenseKeyBackupManifest(DateTimeOffset VerifiedAt, LicenseKeyDatabaseFacts Facts);

public sealed record LicenseKeyStatus(int PlainTextKeys, int EncryptedKeys, int NotEncrypted, int TextToMask, int AuditRowsToMask);

public sealed record LicenseKeyMigrationResult(int Encrypted, int TextMasked, int AuditRowsMasked, int SkippedBecauseChanged);

public sealed record LicenseKeyVerification(
    int Checked,
    IReadOnlyList<Guid> NotEncrypted,
    IReadOnlyList<Guid> Mismatched,
    IReadOnlyList<Guid> Unreadable,
    int TextToMask,
    int AuditRowsToMask)
{
    public bool IsComplete =>
        NotEncrypted.Count == 0 && Mismatched.Count == 0 && Unreadable.Count == 0 && TextToMask == 0 && AuditRowsToMask == 0;
}

/// <summary>
/// Encrypts keys stored before encryption existed and masks keys left in free text. It only adds or masks:
/// the old plain text column is kept, so nothing can be lost until its removal is approved separately.
/// </summary>
public sealed class LicenseKeyMaintenance(AppDbContext db, ILicenseKeyProtector protector, TimeProvider timeProvider)
{
    public static readonly TimeSpan BackupValidFor = TimeSpan.FromHours(24);

    private const int BatchSize = 200;

    private sealed record AssetKeys(Guid Id, string? PlainText, string? Encrypted, string? Spec, string? QrRaw);

    private sealed record RawScanRow(Guid Id, Guid AssetId, string RawScan);

    public async Task<LicenseKeyStatus> GetStatusAsync(CancellationToken ct)
    {
        int plainText = 0, encrypted = 0, notEncrypted = 0, textToMask = 0;
        var keys = new Dictionary<Guid, string>();
        await foreach (var row in ReadAssetsAsync(db, ct))
        {
            plainText += row.PlainText is null ? 0 : 1;
            encrypted += row.Encrypted is null ? 0 : 1;
            notEncrypted += row is { PlainText: not null, Encrypted: null } ? 1 : 0;

            var key = TryReadKey(row);
            Remember(keys, row.Id, key);
            textToMask += NeedsMask(row, key) ? 1 : 0;
        }

        return new LicenseKeyStatus(
            plainText,
            encrypted,
            notEncrypted,
            textToMask + await CountRawScansToMaskAsync(db, keys, ct),
            await CountAuditRowsToMaskAsync(db, keys, ct));
    }

    /// <summary>Compares the live database with a restored copy and returns proof that they match.</summary>
    public async Task<LicenseKeyBackupManifest> CheckRestoreAsync(AppDbContext restored, CancellationToken ct)
    {
        var live = await ReadFactsAsync(db, ct);
        var copy = await ReadFactsAsync(restored, ct);
        return live == copy
            ? new LicenseKeyBackupManifest(timeProvider.GetUtcNow(), live)
            : throw new LicenseKeyBackupException("ข้อมูลในฐานข้อมูลที่กู้คืนไม่ตรงกับฐานข้อมูลจริง");
    }

    public async Task<LicenseKeyMigrationResult> MigrateAsync(LicenseKeyBackupManifest backup, CancellationToken ct)
    {
        await EnsureBackupCoversCurrentDataAsync(backup, ct);

        int encrypted = 0, textMasked = 0, skipped = 0;
        var now = timeProvider.GetUtcNow();
        var keys = new Dictionary<Guid, string>();
        await foreach (var row in ReadAssetsAsync(db, ct))
        {
            var key = row.Encrypted is { } existing ? protector.Unprotect(row.Id, existing) : row.PlainText;
            Remember(keys, row.Id, key);

            var newEncrypted = row.Encrypted ?? (row.PlainText is { } plainText ? ProtectAndConfirm(row.Id, plainText) : null);
            var spec = Mask(row.Spec, key, AssetRules.MaxSpecLength);
            var qrRaw = Mask(row.QrRaw, key, AssetRules.MaxQrRawLength);
            if (newEncrypted == row.Encrypted && spec == row.Spec && qrRaw == row.QrRaw)
            {
                continue;
            }

            // Only if the row is still what was read: a concurrent change is never overwritten.
            var updated = await db.Assets
                .Where(a => a.Id == row.Id
                    && a.LicenseKey == row.PlainText
                    && a.LicenseKeyEncrypted == row.Encrypted
                    && a.Spec == row.Spec
                    && a.QrRaw == row.QrRaw)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(a => a.LicenseKeyEncrypted, newEncrypted)
                        .SetProperty(a => a.Spec, spec)
                        .SetProperty(a => a.QrRaw, qrRaw)
                        .SetProperty(a => a.UpdatedAt, now),
                    ct);

            if (updated == 0)
            {
                skipped++;
                continue;
            }

            encrypted += newEncrypted != row.Encrypted ? 1 : 0;
            textMasked += spec != row.Spec || qrRaw != row.QrRaw ? 1 : 0;
        }

        var rawScansMasked = await MaskRawScansAsync(keys, ct);
        var auditRowsMasked = await MaskAuditRowsAsync(keys, ct);
        var result = new LicenseKeyMigrationResult(encrypted, textMasked + rawScansMasked, auditRowsMasked, skipped);
        if (encrypted + textMasked + rawScansMasked + auditRowsMasked > 0)
        {
            db.AuditLogs.Add(new AuditLog
            {
                At = now,
                Action = AuditAction.LicenseKeyMigration,
                EntityType = nameof(Asset),
                After = JsonSerializer.Serialize(result, ApiJson.Options),
            });
            await db.SaveChangesAsync(ct);
        }

        return result;
    }

    public Task<LicenseKeyVerification> VerifyAsync(CancellationToken ct) => VerifyAsync(db, ct);

    /// <summary>Checks that every key can be opened with the configured encryption keys.</summary>
    public async Task<LicenseKeyVerification> VerifyAsync(AppDbContext database, CancellationToken ct)
    {
        var count = 0;
        var textToMask = 0;
        List<Guid> notEncrypted = [], mismatched = [], unreadable = [];
        var keys = new Dictionary<Guid, string>();

        await foreach (var row in ReadAssetsAsync(database, ct))
        {
            if (row.PlainText is null && row.Encrypted is null)
            {
                textToMask += NeedsMask(row, null) ? 1 : 0;
                continue;
            }

            count++;
            string? key = row.PlainText;
            if (row.Encrypted is null)
            {
                notEncrypted.Add(row.Id);
            }
            else
            {
                try
                {
                    key = protector.Unprotect(row.Id, row.Encrypted);
                    if (row.PlainText is not null && row.PlainText != key)
                    {
                        mismatched.Add(row.Id);
                    }
                }
                catch (CryptographicException)
                {
                    unreadable.Add(row.Id);
                }
            }

            Remember(keys, row.Id, key);
            textToMask += NeedsMask(row, key) ? 1 : 0;
        }

        return new LicenseKeyVerification(
            count,
            notEncrypted,
            mismatched,
            unreadable,
            textToMask + await CountRawScansToMaskAsync(database, keys, ct),
            await CountAuditRowsToMaskAsync(database, keys, ct));
    }

    private async Task EnsureBackupCoversCurrentDataAsync(LicenseKeyBackupManifest backup, CancellationToken ct)
    {
        var age = timeProvider.GetUtcNow() - backup.VerifiedAt;
        if (age < TimeSpan.Zero || age > BackupValidFor)
        {
            throw new LicenseKeyBackupException("ผลทดสอบกู้คืนหมดอายุ กรุณาสำรองและทดสอบกู้คืนใหม่");
        }

        var current = await ReadFactsAsync(db, ct);
        if (current.Assets != backup.Facts.Assets || current.KeysChecksum != backup.Facts.KeysChecksum)
        {
            throw new LicenseKeyBackupException("ข้อมูลเปลี่ยนหลังการสำรอง กรุณาสำรองและทดสอบกู้คืนใหม่");
        }
    }

    private string ProtectAndConfirm(Guid assetId, string plainText)
    {
        var encrypted = protector.Protect(assetId, plainText);
        return protector.Unprotect(assetId, encrypted) == plainText
            ? encrypted
            : throw new CryptographicException("The encrypted value could not be confirmed.");
    }

    private string? TryReadKey(AssetKeys row)
    {
        try
        {
            return row.Encrypted is { } encrypted ? protector.Unprotect(row.Id, encrypted) : row.PlainText;
        }
        catch (CryptographicException)
        {
            return row.PlainText;
        }
    }

    private static void Remember(Dictionary<Guid, string> keys, Guid assetId, string? key)
    {
        if (key is not null)
        {
            keys[assetId] = key;
        }
    }

    private static bool NeedsMask(AssetKeys row, string? key) =>
        Mask(row.Spec, key, AssetRules.MaxSpecLength) != row.Spec || Mask(row.QrRaw, key, AssetRules.MaxQrRawLength) != row.QrRaw;

    /// <summary>Text that masking would push over its column limit is left for a person to shorten.</summary>
    private static string? Mask(string? text, string? key, int maxLength)
    {
        var masked = LicenseKeyText.Redact(text, key);
        return masked?.Length > maxLength ? text : masked;
    }

    private static async Task<LicenseKeyDatabaseFacts> ReadFactsAsync(AppDbContext database, CancellationToken ct)
    {
        int assets = 0, plainText = 0, encrypted = 0;
        using var checksum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await foreach (var row in ReadAssetsAsync(database, ct))
        {
            assets++;
            plainText += row.PlainText is null ? 0 : 1;
            encrypted += row.Encrypted is null ? 0 : 1;
            checksum.AppendData(Encoding.UTF8.GetBytes($"{row.Id:N}\0{row.PlainText}\0{row.Encrypted}\n"));
        }

        return new LicenseKeyDatabaseFacts(
            assets,
            plainText,
            encrypted,
            await database.Users.CountAsync(ct),
            await database.AuditLogs.CountAsync(ct),
            Convert.ToHexStringLower(checksum.GetHashAndReset()));
    }

    private static async IAsyncEnumerable<AssetKeys> ReadAssetsAsync(AppDbContext database, [EnumeratorCancellation] CancellationToken ct)
    {
        Guid? after = null;
        while (true)
        {
            // Read in batches: rows are updated between them on the same connection.
            var query = database.Assets.AsNoTracking();
            if (after is { } last)
            {
                query = query.Where(a => a.Id > last);
            }

            var batch = await query
                .OrderBy(a => a.Id)
                .Take(BatchSize)
                .Select(a => new AssetKeys(a.Id, a.LicenseKey, a.LicenseKeyEncrypted, a.Spec, a.QrRaw))
                .ToListAsync(ct);

            foreach (var row in batch)
            {
                yield return row;
            }

            if (batch.Count < BatchSize)
            {
                yield break;
            }

            after = batch[^1].Id;
        }
    }

    private async Task<int> MaskAuditRowsAsync(Dictionary<Guid, string> keys, CancellationToken ct)
    {
        var masked = 0;
        await foreach (var row in ReadAuditRowsAsync(db, ct))
        {
            var key = KeyOf(keys, row.EntityId);
            var before = MaskJson(row.Before, key);
            var after = MaskJson(row.After, key);
            if (before == row.Before && after == row.After)
            {
                continue;
            }

            masked += await db.AuditLogs
                .Where(a => a.Id == row.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(a => a.Before, before).SetProperty(a => a.After, after), ct);
        }

        return masked;
    }

    private static async Task<int> CountAuditRowsToMaskAsync(AppDbContext database, Dictionary<Guid, string> keys, CancellationToken ct)
    {
        var count = 0;
        await foreach (var row in ReadAuditRowsAsync(database, ct))
        {
            var key = KeyOf(keys, row.EntityId);
            count += MaskJson(row.Before, key) != row.Before || MaskJson(row.After, key) != row.After ? 1 : 0;
        }

        return count;
    }

    /// <summary>Stock count scans keep the text that was typed or scanned, so a key printed on a label can be there.</summary>
    private async Task<int> MaskRawScansAsync(Dictionary<Guid, string> keys, CancellationToken ct)
    {
        var masked = 0;
        await foreach (var row in ReadRawScansAsync(db, ct))
        {
            var raw = Mask(row.RawScan, keys.GetValueOrDefault(row.AssetId), AssetRules.MaxQrRawLength);
            if (raw == row.RawScan)
            {
                continue;
            }

            // Only if the scan is still what was read: a concurrent change is never overwritten.
            masked += await db.StockCountItems
                .Where(i => i.Id == row.Id && i.RawScan == row.RawScan)
                .ExecuteUpdateAsync(setters => setters.SetProperty(i => i.RawScan, raw), ct);
        }

        return masked;
    }

    private static async Task<int> CountRawScansToMaskAsync(AppDbContext database, Dictionary<Guid, string> keys, CancellationToken ct)
    {
        var count = 0;
        await foreach (var row in ReadRawScansAsync(database, ct))
        {
            count += Mask(row.RawScan, keys.GetValueOrDefault(row.AssetId), AssetRules.MaxQrRawLength) != row.RawScan ? 1 : 0;
        }

        return count;
    }

    private static async IAsyncEnumerable<RawScanRow> ReadRawScansAsync(AppDbContext database, [EnumeratorCancellation] CancellationToken ct)
    {
        var after = Guid.Empty;
        while (true)
        {
            var batch = await database.StockCountItems.AsNoTracking()
                .Where(i => i.RawScan != null && i.Id > after)
                .OrderBy(i => i.Id)
                .Take(BatchSize)
                .Select(i => new RawScanRow(i.Id, i.AssetId, i.RawScan!))
                .ToListAsync(ct);

            foreach (var row in batch)
            {
                yield return row;
            }

            if (batch.Count < BatchSize)
            {
                yield break;
            }

            after = batch[^1].Id;
        }
    }

    private static string? KeyOf(Dictionary<Guid, string> keys, string? entityId) =>
        Guid.TryParse(entityId, out var id) ? keys.GetValueOrDefault(id) : null;

    private static async IAsyncEnumerable<AuditLog> ReadAuditRowsAsync(AppDbContext database, [EnumeratorCancellation] CancellationToken ct)
    {
        var after = 0L;
        while (true)
        {
            var batch = await database.AuditLogs.AsNoTracking()
                .Where(a => a.EntityType == nameof(Asset) && a.Id > after)
                .OrderBy(a => a.Id)
                .Take(BatchSize)
                .ToListAsync(ct);

            foreach (var row in batch)
            {
                yield return row;
            }

            if (batch.Count < BatchSize)
            {
                yield break;
            }

            after = batch[^1].Id;
        }
    }

    /// <summary>Masks string values only, and returns the same text when nothing needed masking.</summary>
    private static string? MaskJson(string? json, string? key)
    {
        if (json is null || JsonNode.Parse(json) is not JsonObject values)
        {
            return json;
        }

        var changed = false;
        foreach (var (name, value) in values.ToList())
        {
            if (value is JsonValue text && text.TryGetValue<string>(out var original) && LicenseKeyText.Redact(original, key) is { } masked && masked != original)
            {
                values[name] = masked;
                changed = true;
            }
        }

        return changed ? values.ToJsonString(ApiJson.Options) : json;
    }
}

/// <summary>
/// Maintenance commands, run by an operator: <c>ItAsset.Api license-keys status|check-restore|migrate|verify</c>.
/// There is deliberately no command that removes the plain text column.
/// </summary>
public static class LicenseKeyCommand
{
    public const string Name = "license-keys";
    public const int Success = 0;
    public const int Failed = 1;
    public const int UsageError = 2;

    private const string Usage = """
        การใช้งาน:
          license-keys status
          license-keys check-restore --restored "<connection string ของฐานข้อมูลที่กู้คืน>" --manifest <ไฟล์ผลตรวจ>
          license-keys migrate --manifest <ไฟล์ผลตรวจ>
          license-keys verify [--connection "<connection string>"]
        """;

    public static bool IsRequested(string[] args) => args.FirstOrDefault() == Name;

    public static AppDbContext OpenDatabase(string connectionString) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).UseSnakeCaseNamingConvention().Options);

    public static async Task<int> RunAsync(IServiceProvider services, IConfiguration configuration, string[] args, TextWriter output, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var maintenance = scope.ServiceProvider.GetRequiredService<LicenseKeyMaintenance>();
        try
        {
            return args.ElementAtOrDefault(1) switch
            {
                "status" => await StatusAsync(maintenance, output, ct),
                "check-restore" => await CheckRestoreAsync(maintenance, configuration, output, ct),
                "migrate" => await MigrateAsync(maintenance, configuration, output, ct),
                "verify" => await VerifyAsync(maintenance, configuration, output, ct),
                _ => ShowUsage(output),
            };
        }
        catch (LicenseKeyBackupException exception)
        {
            await output.WriteLineAsync($"ไม่สำเร็จ: {exception.Message}");
            return Failed;
        }
    }

    private static int ShowUsage(TextWriter output)
    {
        output.WriteLine(Usage);
        return UsageError;
    }

    private static async Task<int> StatusAsync(LicenseKeyMaintenance maintenance, TextWriter output, CancellationToken ct)
    {
        var status = await maintenance.GetStatusAsync(ct);
        await output.WriteLineAsync($"คีย์ในคอลัมน์เดิม: {status.PlainTextKeys}");
        await output.WriteLineAsync($"คีย์ที่เข้ารหัสแล้ว: {status.EncryptedKeys}");
        await output.WriteLineAsync($"คีย์ที่ยังไม่เข้ารหัส: {status.NotEncrypted}");
        await output.WriteLineAsync($"ทรัพย์สินที่ต้องปิดบังข้อความ: {status.TextToMask}");
        await output.WriteLineAsync($"แถว audit ที่ต้องปิดบัง: {status.AuditRowsToMask}");
        return Success;
    }

    private static async Task<int> CheckRestoreAsync(LicenseKeyMaintenance maintenance, IConfiguration configuration, TextWriter output, CancellationToken ct)
    {
        if (configuration["restored"] is not { Length: > 0 } connection || configuration["manifest"] is not { Length: > 0 } path)
        {
            return ShowUsage(output);
        }

        await using var restored = OpenDatabase(connection);
        var manifest = await maintenance.CheckRestoreAsync(restored, ct);
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(manifest, ApiJson.Options), ct);
        await output.WriteLineAsync($"กู้คืนตรงกับข้อมูลจริง: ทรัพย์สิน {manifest.Facts.Assets} รายการ บันทึกผลที่ {path}");
        return Success;
    }

    private static async Task<int> MigrateAsync(LicenseKeyMaintenance maintenance, IConfiguration configuration, TextWriter output, CancellationToken ct)
    {
        if (configuration["manifest"] is not { Length: > 0 } path)
        {
            return ShowUsage(output);
        }

        if (!File.Exists(path))
        {
            await output.WriteLineAsync("ไม่สำเร็จ: ไม่พบไฟล์ผลทดสอบกู้คืน");
            return Failed;
        }

        var manifest = JsonSerializer.Deserialize<LicenseKeyBackupManifest>(await File.ReadAllTextAsync(path, ct), ApiJson.Options)
            ?? throw new LicenseKeyBackupException("อ่านไฟล์ผลทดสอบกู้คืนไม่ได้");
        var result = await maintenance.MigrateAsync(manifest, ct);
        await output.WriteLineAsync($"เข้ารหัสเพิ่ม: {result.Encrypted}");
        await output.WriteLineAsync($"ปิดบังข้อความ: {result.TextMasked}");
        await output.WriteLineAsync($"ปิดบังแถว audit: {result.AuditRowsMasked}");
        await output.WriteLineAsync($"ข้ามเพราะข้อมูลเปลี่ยนระหว่างทำ: {result.SkippedBecauseChanged}");
        return result.SkippedBecauseChanged == 0 ? Success : Failed;
    }

    private static async Task<int> VerifyAsync(LicenseKeyMaintenance maintenance, IConfiguration configuration, TextWriter output, CancellationToken ct)
    {
        LicenseKeyVerification result;
        if (configuration["connection"] is { Length: > 0 } connection)
        {
            await using var database = OpenDatabase(connection);
            result = await maintenance.VerifyAsync(database, ct);
        }
        else
        {
            result = await maintenance.VerifyAsync(ct);
        }

        await output.WriteLineAsync($"ตรวจคีย์: {result.Checked}");
        await output.WriteLineAsync($"ยังไม่เข้ารหัส: {result.NotEncrypted.Count}, ค่าไม่ตรง: {result.Mismatched.Count}, เปิดไม่ได้: {result.Unreadable.Count}");
        await output.WriteLineAsync($"ข้อความที่ต้องปิดบัง: {result.TextToMask}, แถว audit ที่ต้องปิดบัง: {result.AuditRowsToMask}");
        foreach (var id in result.NotEncrypted.Concat(result.Mismatched).Concat(result.Unreadable))
        {
            await output.WriteLineAsync($"ต้องตรวจทรัพย์สิน: {id}");
        }

        return result.IsComplete ? Success : Failed;
    }
}
