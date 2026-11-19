using System.Text.Json.Nodes;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Security;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.StockCounts;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItAsset.Api.Tests.Assets;

/// <summary>Moving keys that were stored before encryption, without being able to lose one.</summary>
[Collection(ApiCollection.Name)]
public class LicenseKeyMaintenanceTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Secret = "AAAAA-BBBBB-CCCCC-DDDDD";
    private const string RestoredDatabase = "license_restore_check";

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private Task<Asset> OldAssetAsync(string? key = Secret, string? spec = null, string? qrRaw = null) =>
        factory.Data.CreateAssetAsync(a =>
        {
            a.SerialNumber = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
            a.LicenseKey = key;
            a.Spec = spec;
            a.QrRaw = qrRaw;
        });

    private Task<Asset> StoredAsync(Guid id) => factory.QueryAsync(db => db.Assets.AsNoTracking().Single(a => a.Id == id));

    private async Task<T> UseAsync<T>(Func<LicenseKeyMaintenance, Task<T>> action, IServiceProvider? services = null)
    {
        await using var scope = (services ?? factory.Services).CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<LicenseKeyMaintenance>());
    }

    private static AppDbContext Open(string connectionString) => LicenseKeyCommand.OpenDatabase(connectionString);

    private async Task<LicenseKeyBackupManifest> VerifiedBackupAsync()
    {
        await using var restored = Open(await factory.RestoreCopyAsync(RestoredDatabase));
        return await UseAsync(m => m.CheckRestoreAsync(restored, CancellationToken.None));
    }

    private async Task<LicenseKeyMigrationResult> MigrateAsync() =>
        await UseAsync(async m => await m.MigrateAsync(await VerifiedBackupAsync(), CancellationToken.None));

    private string Decrypt(Asset asset)
    {
        using var scope = factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<ILicenseKeyProtector>().Unprotect(asset.Id, asset.LicenseKeyEncrypted!);
    }

    [Fact]
    public async Task Migration_encrypts_old_keys_and_keeps_the_plain_text_column()
    {
        var asset = await OldAssetAsync();

        var result = await MigrateAsync();

        result.Encrypted.Should().Be(1);
        var stored = await StoredAsync(asset.Id);
        stored.LicenseKey.Should().Be(Secret);
        Decrypt(stored).Should().Be(Secret);
        (await UseAsync(m => m.VerifyAsync(CancellationToken.None))).IsComplete.Should().BeTrue();
    }

    [Fact]
    public async Task Migration_masks_keys_in_text_and_in_the_audit_history()
    {
        var asset = await OldAssetAsync(spec: $"ติดตั้งด้วย {Secret}", qrRaw: $"License Key: {Secret}\nหมายเลขเครื่อง : A1");
        var entityId = asset.Id.ToString();
        (await factory.QueryAsync(db => db.AuditLogs.AsNoTracking().Single(a => a.EntityId == entityId).After)).Should().Contain(Secret);

        var result = await MigrateAsync();

        result.TextMasked.Should().Be(1);
        result.AuditRowsMasked.Should().Be(1);
        var stored = await StoredAsync(asset.Id);
        stored.Spec.Should().Be("ติดตั้งด้วย ***");
        stored.QrRaw.Should().Be("License Key: ***\nหมายเลขเครื่อง : A1");
        var audit = await factory.QueryAsync(db => db.AuditLogs.AsNoTracking().Single(a => a.EntityId == entityId && a.Action == AuditAction.Create));
        audit.After.Should().NotContain(Secret);
        JsonNode.Parse(audit.After!)!["qrRaw"]!.GetValue<string>().Should().StartWith("License Key: ***");
    }

    [Fact]
    public async Task Migration_masks_keys_left_in_stock_count_scans()
    {
        var asset = await OldAssetAsync();
        var user = await factory.CreateUserAsync(UserRole.Staff);
        await factory.ExecuteAsync(async db =>
        {
            var count = new StockCount { Name = "รอบทดสอบ", FiscalYear = 2026, OpenedBy = user.Id, OpenedAt = DateTimeOffset.UtcNow };
            db.StockCounts.Add(count);
            db.StockCountItems.Add(new StockCountItem
            {
                StockCountId = count.Id,
                AssetId = asset.Id,
                ExpectedLocationId = asset.LocationId,
                Result = StockCountResult.Found,
                RawScan = $"Serial Number: SN1\nLicense Key: {Secret}\nเครื่องนี้ {Secret}",
            });
            await db.SaveChangesAsync();
        });

        (await UseAsync(m => m.GetStatusAsync(CancellationToken.None))).TextToMask.Should().Be(1);

        var result = await MigrateAsync();

        result.TextMasked.Should().Be(1);
        var scan = await factory.QueryAsync(db => db.StockCountItems.AsNoTracking().Single(i => i.AssetId == asset.Id).RawScan);
        scan.Should().Be("Serial Number: SN1\nLicense Key: ***\nเครื่องนี้ ***");
        (await UseAsync(m => m.VerifyAsync(CancellationToken.None))).IsComplete.Should().BeTrue();
    }

    [Fact]
    public async Task Migration_is_recorded_in_the_audit_log_without_any_key()
    {
        await OldAssetAsync();

        await MigrateAsync();

        var row = await factory.QueryAsync(db => db.AuditLogs.AsNoTracking().Single(a => a.Action == AuditAction.LicenseKeyMigration));
        row.After.Should().NotContain(Secret);
    }

    [Fact]
    public async Task Running_the_migration_again_changes_nothing()
    {
        var asset = await OldAssetAsync(qrRaw: $"License Key: {Secret}");
        await MigrateAsync();
        var first = await StoredAsync(asset.Id);

        var second = await MigrateAsync();

        second.Should().Be(new LicenseKeyMigrationResult(0, 0, 0, 0));
        (await StoredAsync(asset.Id)).LicenseKeyEncrypted.Should().Be(first.LicenseKeyEncrypted);
    }

    [Fact]
    public async Task Migration_needs_a_backup_that_was_restored_recently()
    {
        await OldAssetAsync();
        var manifest = await VerifiedBackupAsync();
        factory.Clock.Advance(LicenseKeyMaintenance.BackupValidFor + TimeSpan.FromMinutes(1));

        var migrate = () => UseAsync(m => m.MigrateAsync(manifest, CancellationToken.None));

        await migrate.Should().ThrowAsync<LicenseKeyBackupException>();
        (await factory.QueryAsync(db => db.Assets.Count(a => a.LicenseKeyEncrypted != null))).Should().Be(0);
    }

    [Fact]
    public async Task Migration_refuses_a_backup_older_than_the_current_keys()
    {
        await OldAssetAsync();
        var manifest = await VerifiedBackupAsync();
        await OldAssetAsync("NEWER-KEY-1");

        var migrate = () => UseAsync(m => m.MigrateAsync(manifest, CancellationToken.None));

        await migrate.Should().ThrowAsync<LicenseKeyBackupException>();
    }

    [Fact]
    public async Task Restore_check_notices_a_copy_with_missing_data()
    {
        await OldAssetAsync();
        var missing = await OldAssetAsync("SECOND-KEY-2");
        var connection = await factory.RestoreCopyAsync(RestoredDatabase);
        await using var restored = Open(connection);
        await restored.Assets.Where(a => a.Id == missing.Id).ExecuteDeleteAsync();

        var check = () => UseAsync(m => m.CheckRestoreAsync(restored, CancellationToken.None));

        await check.Should().ThrowAsync<LicenseKeyBackupException>();
    }

    [Fact]
    public async Task Restore_check_notices_a_copy_with_a_different_key()
    {
        var asset = await OldAssetAsync();
        var connection = await factory.RestoreCopyAsync(RestoredDatabase);
        await using var restored = Open(connection);
        await restored.Assets.Where(a => a.Id == asset.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.LicenseKey, "CHANGED-KEY"));

        var check = () => UseAsync(m => m.CheckRestoreAsync(restored, CancellationToken.None));

        await check.Should().ThrowAsync<LicenseKeyBackupException>();
    }

    [Fact]
    public async Task Backup_taken_after_the_migration_can_be_restored_and_opened()
    {
        var asset = await OldAssetAsync();
        await MigrateAsync();

        await using var restored = Open(await factory.RestoreCopyAsync(RestoredDatabase));
        var verification = await UseAsync(m => m.VerifyAsync(restored, CancellationToken.None));

        verification.IsComplete.Should().BeTrue();
        verification.Checked.Should().Be(1);
        Decrypt(await restored.Assets.AsNoTracking().SingleAsync(a => a.Id == asset.Id)).Should().Be(Secret);
    }

    [Fact]
    public async Task Verification_reports_keys_that_are_not_encrypted_yet()
    {
        var asset = await OldAssetAsync();

        var result = await UseAsync(m => m.VerifyAsync(CancellationToken.None));

        result.IsComplete.Should().BeFalse();
        result.NotEncrypted.Should().Equal(asset.Id);
    }

    [Fact]
    public async Task Verification_reports_a_damaged_value()
    {
        var asset = await OldAssetAsync();
        await MigrateAsync();
        await factory.ExecuteAsync(db => db.Assets.Where(a => a.Id == asset.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.LicenseKeyEncrypted, "v1.1.AAAA.BBBB.CCCC")));

        var result = await UseAsync(m => m.VerifyAsync(CancellationToken.None));

        result.IsComplete.Should().BeFalse();
        result.Unreadable.Should().Equal(asset.Id);
    }

    [Fact]
    public async Task Verification_reports_a_value_that_differs_from_the_plain_text()
    {
        var asset = await OldAssetAsync();
        await MigrateAsync();
        await factory.ExecuteAsync(db => db.Assets.Where(a => a.Id == asset.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.LicenseKey, "OTHER-VALUE")));

        var result = await UseAsync(m => m.VerifyAsync(CancellationToken.None));

        result.IsComplete.Should().BeFalse();
        result.Mismatched.Should().Equal(asset.Id);
    }

    [Fact]
    public async Task Row_changed_during_the_migration_is_left_for_the_next_run()
    {
        var asset = await OldAssetAsync();
        var manifest = await VerifiedBackupAsync();
        await using var host = new RaceHost(factory);
        var gate = host.Sql.Arm(RaceHost.UpdatesAsset);
        var migration = UseAsync(m => m.MigrateAsync(manifest, CancellationToken.None), host.Services);
        await gate.Reached;

        await factory.ExecuteAsync(db => db.Assets.Where(a => a.Id == asset.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.LicenseKey, "CHANGED-MEANWHILE")));
        gate.Open();

        (await migration).SkippedBecauseChanged.Should().Be(1);
        var stored = await StoredAsync(asset.Id);
        stored.LicenseKey.Should().Be("CHANGED-MEANWHILE");
        stored.LicenseKeyEncrypted.Should().BeNull();

        await MigrateAsync();
        Decrypt(await StoredAsync(asset.Id)).Should().Be("CHANGED-MEANWHILE");
    }

    [Fact]
    public async Task Parallel_migrations_leave_every_key_readable()
    {
        for (var i = 0; i < 12; i++)
        {
            await OldAssetAsync($"PARALLEL-KEY-{i}", qrRaw: $"License Key: PARALLEL-KEY-{i}");
        }

        var manifest = await VerifiedBackupAsync();

        // A run that starts after another changed the data stops safely, because its backup no longer matches.
        var runs = await Task.WhenAll(Enumerable.Range(0, 3).Select(async _ =>
        {
            try
            {
                await UseAsync(m => m.MigrateAsync(manifest, CancellationToken.None));
                return true;
            }
            catch (LicenseKeyBackupException)
            {
                return false;
            }
        }));

        runs.Should().Contain(true);
        (await UseAsync(m => m.VerifyAsync(CancellationToken.None))).IsComplete.Should().BeTrue();
        (await factory.QueryAsync(db => db.Assets.Count(a => a.LicenseKey != null))).Should().Be(12);
    }

    private async Task<(int ExitCode, string Output)> RunCommandAsync(params string[] args)
    {
        var values = new Dictionary<string, string?>();
        for (var i = 1; i + 1 < args.Length; i += 2)
        {
            values[args[i].TrimStart('-')] = args[i + 1];
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        using var output = new StringWriter();
        var exitCode = await LicenseKeyCommand.RunAsync(factory.Services, configuration, ["license-keys", .. args], output, CancellationToken.None);
        return (exitCode, output.ToString());
    }

    [Fact]
    public async Task Command_runs_the_whole_procedure_and_never_prints_a_key()
    {
        await OldAssetAsync(qrRaw: $"License Key: {Secret}");
        var connection = await factory.RestoreCopyAsync(RestoredDatabase);
        var manifest = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.verified.json");
        try
        {
            var steps = new[]
            {
                await RunCommandAsync("status"),
                await RunCommandAsync("check-restore", "--restored", connection, "--manifest", manifest),
                await RunCommandAsync("migrate", "--manifest", manifest),
                await RunCommandAsync("verify"),
            };

            steps.Select(step => step.ExitCode).Should().AllBeEquivalentTo(0);
            string.Concat(steps.Select(step => step.Output)).Should().NotContain(Secret);
            (await File.ReadAllTextAsync(manifest)).Should().NotContain(Secret);
        }
        finally
        {
            File.Delete(manifest);
        }
    }

    [Fact]
    public async Task Command_refuses_to_migrate_without_a_manifest()
    {
        var asset = await OldAssetAsync();

        (await RunCommandAsync("migrate")).ExitCode.Should().Be(LicenseKeyCommand.UsageError);

        (await StoredAsync(asset.Id)).LicenseKeyEncrypted.Should().BeNull();
    }

    [Fact]
    public async Task Command_reports_failure_when_verification_finds_a_problem()
    {
        await OldAssetAsync();

        (await RunCommandAsync("verify")).ExitCode.Should().Be(LicenseKeyCommand.Failed);
    }

    [Fact]
    public async Task Command_explains_an_unknown_action()
    {
        (await RunCommandAsync("drop-column")).ExitCode.Should().Be(LicenseKeyCommand.UsageError);
    }
}
