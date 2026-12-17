using ItAsset.Api.Modules.Alerts;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Loans;
using ItAsset.Api.Modules.Notifications;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ItAsset.Api.Tests.Alerts;

[Collection(ApiCollection.Name)]
public class AlertScanTests(ApiFactory factory) : IAsyncLifetime
{
    private static readonly DateOnly Today = new(2026, 11, 18);

    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        factory.Clock.Now = new DateTimeOffset(2026, 11, 18, 0, 30, 0, TimeSpan.Zero); // 07:30 in Bangkok
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<int> ScanAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AlertScanService>().RunAsync(CancellationToken.None);
    }

    private Task<List<Notification>> AllAsync() =>
        factory.QueryAsync(db => db.Notifications.AsNoTracking().OrderBy(n => n.Message).ToList());

    [Theory]
    [InlineData(90, true)]
    [InlineData(61, true)]
    [InlineData(31, true)]
    [InlineData(30, true)]
    [InlineData(7, true)]
    [InlineData(0, true)]
    [InlineData(91, false)]
    [InlineData(-1, false)]
    public async Task Warranty_alerts_start_inside_the_widest_threshold_and_never_after_expiry(int daysLeft, bool alerted)
    {
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        await factory.Data.CreateAssetAsync(a => a.WarrantyEnd = Today.AddDays(daysLeft));

        await ScanAsync();

        var notes = await AllAsync();
        (notes.Count == 1).Should().Be(alerted);
        if (alerted)
        {
            notes[0].UserId.Should().Be(staff.Id);
            notes[0].Type.Should().Be(NotificationType.WarrantyExpiring);
            notes[0].EmailPending.Should().BeTrue();
        }
    }

    [Fact]
    public async Task Licence_and_maintenance_dates_are_scanned_and_go_to_every_active_staff_and_admin_only()
    {
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var admin = await factory.CreateUserAsync(UserRole.Admin);
        await factory.CreateUserAsync(UserRole.User);
        await factory.CreateUserAsync(UserRole.Staff, isActive: false);
        await factory.Data.CreateAssetAsync(a =>
        {
            a.LicenseExpiry = Today.AddDays(20);
            a.NextMaintenanceDate = Today.AddDays(5);
        });

        (await ScanAsync()).Should().Be(4);

        var notes = await AllAsync();
        notes.Select(n => n.UserId).Distinct().Should().BeEquivalentTo([staff.Id, admin.Id]);
        notes.Select(n => n.Type).Distinct().Should().BeEquivalentTo([NotificationType.LicenseExpiring, NotificationType.MaintenanceDue]);
    }

    [Fact]
    public async Task Running_again_does_not_repeat_an_alert_but_crossing_a_threshold_raises_a_new_one()
    {
        await factory.CreateUserAsync(UserRole.Staff);
        await factory.Data.CreateAssetAsync(a => a.WarrantyEnd = Today.AddDays(40));

        (await ScanAsync()).Should().Be(1);
        (await ScanAsync()).Should().Be(0);
        factory.Clock.Advance(TimeSpan.FromDays(10)); // 30 days left: now inside the 30-day threshold
        (await ScanAsync()).Should().Be(1);
        (await ScanAsync()).Should().Be(0);

        (await AllAsync()).Should().HaveCount(2);
    }

    [Fact]
    public async Task Disposed_assets_raise_no_alerts()
    {
        await factory.CreateUserAsync(UserRole.Staff);
        await factory.Data.CreateAssetAsync(a =>
        {
            a.WarrantyEnd = Today.AddDays(5);
            a.Status = AssetStatus.Disposed;
        });

        (await ScanAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Overdue_loans_alert_the_borrower_and_staff_once_a_day()
    {
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var borrower = await factory.CreateUserAsync(UserRole.User);
        var category = await factory.Data.CreateCategoryAsync();
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.Status = AssetStatus.InUse;
            a.HolderUserId = borrower.Id;
        });
        await factory.ExecuteAsync(async db =>
        {
            db.LoanRequests.Add(new LoanRequest
            {
                RequesterId = borrower.Id, CategoryId = category.Id, AssetId = asset.Id, Purpose = "x", Status = LoanStatus.Approved,
                StartDate = Today.AddDays(-10), DueDate = Today.AddDays(-1),
            });
            await db.SaveChangesAsync();
        });

        (await ScanAsync()).Should().Be(2);
        (await ScanAsync()).Should().Be(0);
        (await AllAsync()).Select(n => n.UserId).Should().BeEquivalentTo([staff.Id, borrower.Id]);
        (await AllAsync()).Single(n => n.UserId == borrower.Id).Link.Should().Be("/me");
        (await AllAsync()).Single(n => n.UserId == staff.Id).Link.Should().Be($"/assets/{asset.Id}");

        factory.Clock.Advance(TimeSpan.FromDays(1));
        (await ScanAsync()).Should().Be(2);
    }

    [Fact]
    public async Task A_loan_due_today_or_later_is_not_overdue()
    {
        await factory.CreateUserAsync(UserRole.Staff);
        var borrower = await factory.CreateUserAsync(UserRole.User);
        var category = await factory.Data.CreateCategoryAsync();
        var asset = await factory.Data.CreateAssetAsync();
        await factory.ExecuteAsync(async db =>
        {
            db.LoanRequests.Add(new LoanRequest
            {
                RequesterId = borrower.Id, CategoryId = category.Id, AssetId = asset.Id, Purpose = "x", Status = LoanStatus.Approved,
                StartDate = Today.AddDays(-3), DueDate = Today,
            });
            await db.SaveChangesAsync();
        });

        (await ScanAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Thresholds_can_be_changed_in_the_settings_table()
    {
        await factory.CreateUserAsync(UserRole.Staff);
        await factory.ExecuteAsync(async db =>
        {
            db.SystemSettings.Add(new SystemSetting { Key = AlertScanService.ThresholdsKey, Value = "[10]" });
            await db.SaveChangesAsync();
        });
        await factory.Data.CreateAssetAsync(a => a.WarrantyEnd = Today.AddDays(11));

        (await ScanAsync()).Should().Be(0);
        factory.Clock.Advance(TimeSpan.FromDays(1));
        (await ScanAsync()).Should().Be(1);
    }

    [Fact]
    public async Task With_the_recipient_role_set_to_ADMIN_only_admins_are_mailed_but_staff_still_get_the_in_app_alert()
    {
        var admin = await factory.CreateUserAsync(UserRole.Admin);
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        await factory.ExecuteAsync(async db =>
        {
            db.SystemSettings.Add(new SystemSetting { Key = AlertScanService.RecipientRoleKey, Value = "ADMIN" });
            await db.SaveChangesAsync();
        });
        await factory.Data.CreateAssetAsync(a => a.WarrantyEnd = Today.AddDays(5));

        await ScanAsync();

        var notes = await AllAsync();
        notes.Single(n => n.UserId == admin.Id).EmailPending.Should().BeTrue();
        notes.Single(n => n.UserId == staff.Id).EmailPending.Should().BeFalse();
    }

    [Fact]
    public async Task In_ADMIN_mode_a_staff_borrower_is_still_mailed_about_their_own_overdue_loan()
    {
        await factory.CreateUserAsync(UserRole.Admin);
        var borrower = await factory.CreateUserAsync(UserRole.Staff);
        var category = await factory.Data.CreateCategoryAsync();
        var asset = await factory.Data.CreateAssetAsync(a => { a.Status = AssetStatus.InUse; a.HolderUserId = borrower.Id; });
        await factory.ExecuteAsync(async db =>
        {
            db.SystemSettings.Add(new SystemSetting { Key = AlertScanService.RecipientRoleKey, Value = "ADMIN" });
            db.LoanRequests.Add(new LoanRequest
            {
                RequesterId = borrower.Id, CategoryId = category.Id, AssetId = asset.Id, Purpose = "x", Status = LoanStatus.Approved,
                StartDate = Today.AddDays(-10), DueDate = Today.AddDays(-1),
            });
            await db.SaveChangesAsync();
        });

        await ScanAsync();

        (await AllAsync()).Single(n => n.UserId == borrower.Id).EmailPending.Should().BeTrue();
    }
}
