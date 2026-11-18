using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Disposals;
using ItAsset.Api.Modules.Loans;
using ItAsset.Api.Modules.Maintenance;
using ItAsset.Api.Modules.Movements;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Audit;

/// <summary>Spec §12: every business flow leaves an audit row naming who did what.</summary>
[Collection(ApiCollection.Name)]
public class FlowAuditTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private Task<List<AuditLog>> AuditOfAsync(string entityType) =>
        factory.QueryAsync(db => db.AuditLogs.AsNoTracking().Where(a => a.EntityType == entityType).ToList());

    [Fact]
    public async Task Assigning_an_asset_audits_the_movement_and_the_asset_change_with_the_actor()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync();
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);

        (await client.PostAsJsonAsync($"/api/v1/assets/{asset.Id}/assign", new { holderId = holder.Id }, ApiJson.Options))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        (await AuditOfAsync(nameof(AssetMovement))).Should().ContainSingle(a => a.Action == AuditAction.Create && a.UserId == staff.Id);
        (await AuditOfAsync(nameof(Asset))).Should().Contain(a => a.Action == AuditAction.Update && a.EntityId == asset.Id.ToString() && a.UserId == staff.Id);
    }

    [Fact]
    public async Task Requesting_a_loan_audits_the_request()
    {
        var category = await factory.Data.CreateCategoryAsync();
        var user = await factory.CreateUserAsync(UserRole.User);
        var client = await factory.CreateClientForAsync(user);
        var today = DateOnly.FromDateTime(factory.Clock.GetUtcNow().UtcDateTime);

        (await client.PostAsJsonAsync("/api/v1/loan-requests", new
        {
            categoryId = category.Id,
            purpose = "ใช้ในการอบรม",
            startDate = today.AddDays(1),
            dueDate = today.AddDays(3),
        }, ApiJson.Options)).StatusCode.Should().Be(HttpStatusCode.Created);

        (await AuditOfAsync(nameof(LoanRequest))).Should().ContainSingle(a => a.Action == AuditAction.Create && a.UserId == user.Id);
    }

    [Fact]
    public async Task Reporting_a_repair_audits_the_record_with_the_actor()
    {
        var user = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.Status = AssetStatus.InUse;
            a.HolderUserId = user.Id;
        });
        var client = await factory.CreateClientForAsync(user);

        (await client.PostAsJsonAsync("/api/v1/maintenance", new { assetId = asset.Id, symptom = "เปิดไม่ติด" }, ApiJson.Options))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        (await AuditOfAsync(nameof(MaintenanceRecord))).Should().ContainSingle(a => a.Action == AuditAction.Create && a.UserId == user.Id);
    }

    [Fact]
    public async Task Disposing_an_asset_audits_the_disposal_and_the_asset_status_change()
    {
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.PurchaseDate = new DateOnly(2025, 10, 1);
            a.PurchasePrice = 30001m;
        });
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);

        (await client.PostAsJsonAsync($"/api/v1/assets/{asset.Id}/dispose",
            new { method = "DESTROY", reason = "ชำรุด", approvalDocNo = "พส 1/2569", disposedAt = "2026-11-01" }, ApiJson.Options))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        (await AuditOfAsync(nameof(Disposal))).Should().ContainSingle(a => a.Action == AuditAction.Create && a.UserId == staff.Id);
        (await AuditOfAsync(nameof(Asset))).Should().Contain(a => a.Action == AuditAction.Update && a.After!.Contains("DISPOSED"));
    }
}
