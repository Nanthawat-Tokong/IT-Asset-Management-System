using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Notifications;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Notifications;

[Collection(ApiCollection.Name)]
public class NotificationsTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<Notification> AddAsync(Guid userId, bool read = false, string message = "ข้อความ")
    {
        var n = new Notification { UserId = userId, Type = NotificationType.LoanRequested, Message = message, IsRead = read };
        await factory.ExecuteAsync(async db =>
        {
            db.Notifications.Add(n);
            await db.SaveChangesAsync();
        });
        return n;
    }

    private Task<List<Notification>> StoredAsync(Guid userId) =>
        factory.QueryAsync(db => db.Notifications.AsNoTracking().Where(n => n.UserId == userId).OrderBy(n => n.CreatedAt).ToList());

    [Fact]
    public async Task A_user_lists_only_their_own_newest_first_with_an_unread_count()
    {
        var me = await factory.CreateUserAsync(UserRole.User);
        var other = await factory.CreateUserAsync(UserRole.User);
        await AddAsync(me.Id, message: "เก่า");
        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await AddAsync(me.Id, message: "ใหม่");
        await AddAsync(me.Id, read: true, message: "อ่านแล้ว");
        await AddAsync(other.Id, message: "ของคนอื่น");
        var client = await factory.CreateClientForAsync(me);

        var page = await (await client.GetAsync("/api/v1/notifications")).ReadJsonAsync<PagedResult<NotificationDto>>();
        var unread = await (await client.GetAsync("/api/v1/notifications?unreadOnly=true")).ReadJsonAsync<PagedResult<NotificationDto>>();
        var count = await (await client.GetAsync("/api/v1/notifications/unread-count")).ReadJsonAsync<UnreadCountDto>();

        page.Total.Should().Be(3);
        page.Items.Select(i => i.Message).Should().NotContain("ของคนอื่น");
        unread.Items.Should().HaveCount(2);
        count.Count.Should().Be(2);
    }

    [Fact]
    public async Task Marking_read_changes_only_my_notification_and_someone_elses_is_404()
    {
        var me = await factory.CreateUserAsync(UserRole.User);
        var other = await factory.CreateUserAsync(UserRole.User);
        var mine = await AddAsync(me.Id);
        var theirs = await AddAsync(other.Id);
        var client = await factory.CreateClientForAsync(me);

        (await client.PostAsync($"/api/v1/notifications/{mine.Id}/read", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.PostAsync($"/api/v1/notifications/{theirs.Id}/read", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.PostAsync($"/api/v1/notifications/{Guid.NewGuid()}/read", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await StoredAsync(me.Id)).Single().IsRead.Should().BeTrue();
        (await StoredAsync(other.Id)).Single().IsRead.Should().BeFalse();
    }

    [Fact]
    public async Task Read_all_touches_only_my_notifications()
    {
        var me = await factory.CreateUserAsync(UserRole.Staff);
        var other = await factory.CreateUserAsync(UserRole.Staff);
        await AddAsync(me.Id);
        await AddAsync(me.Id);
        await AddAsync(other.Id);
        var client = await factory.CreateClientForAsync(me);

        (await client.PostAsync("/api/v1/notifications/read-all", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await StoredAsync(me.Id)).Should().OnlyContain(n => n.IsRead);
        (await StoredAsync(other.Id)).Should().OnlyContain(n => !n.IsRead);
    }

    [Fact]
    public async Task Anonymous_callers_and_deactivated_accounts_are_refused()
    {
        var me = await factory.CreateUserAsync(UserRole.User);
        var client = await factory.CreateClientForAsync(me);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == me.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false)));

        (await factory.CreateApiClient().GetAsync("/api/v1/notifications")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await client.GetAsync("/api/v1/notifications")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_loan_request_notifies_every_active_staff_and_admin_but_not_users_or_the_requester()
    {
        var requester = await factory.CreateUserAsync(UserRole.User);
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var admin = await factory.CreateUserAsync(UserRole.Admin);
        var inactiveStaff = await factory.CreateUserAsync(UserRole.Staff, isActive: false);
        var otherUser = await factory.CreateUserAsync(UserRole.User);
        var category = await factory.Data.CreateCategoryAsync();
        var client = await factory.CreateClientForAsync(requester);

        var response = await client.PostAsJsonAsync("/api/v1/loan-requests", new
        {
            categoryId = category.Id, purpose = "ประชุม",
            startDate = DateOnly.FromDateTime(factory.Clock.GetUtcNow().UtcDateTime.AddDays(1)),
            dueDate = DateOnly.FromDateTime(factory.Clock.GetUtcNow().UtcDateTime.AddDays(3)),
        }, ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await StoredAsync(staff.Id)).Should().ContainSingle(n => n.Type == NotificationType.LoanRequested);
        (await StoredAsync(admin.Id)).Should().ContainSingle(n => n.Type == NotificationType.LoanRequested);
        (await StoredAsync(inactiveStaff.Id)).Should().BeEmpty();
        (await StoredAsync(otherUser.Id)).Should().BeEmpty();
        (await StoredAsync(requester.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task Approving_or_rejecting_a_request_notifies_the_requester()
    {
        var requester = await factory.CreateUserAsync(UserRole.User);
        var category = await factory.Data.CreateCategoryAsync();
        var spare = await factory.Data.CreateAssetAsync();
        var tomorrow = DateOnly.FromDateTime(factory.Clock.GetUtcNow().UtcDateTime.AddDays(1));
        var approvedLoan = new ItAsset.Api.Modules.Loans.LoanRequest
        {
            RequesterId = requester.Id, CategoryId = category.Id, Purpose = "a", StartDate = tomorrow, DueDate = tomorrow.AddDays(2),
            Status = ItAsset.Api.Modules.Loans.LoanStatus.Pending,
        };
        var rejectedLoan = new ItAsset.Api.Modules.Loans.LoanRequest
        {
            RequesterId = requester.Id, CategoryId = category.Id, Purpose = "b", StartDate = tomorrow, DueDate = tomorrow.AddDays(2),
            Status = ItAsset.Api.Modules.Loans.LoanStatus.Pending,
        };
        await factory.ExecuteAsync(async db =>
        {
            db.AddRange(approvedLoan, rejectedLoan);
            await db.SaveChangesAsync();
        });
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);

        (await staff.PostAsJsonAsync($"/api/v1/loan-requests/{approvedLoan.Id}/approve", new { assetId = spare.Id }, ApiJson.Options))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await staff.PostAsJsonAsync($"/api/v1/loan-requests/{rejectedLoan.Id}/reject", new { note = "ไม่พร้อม" }, ApiJson.Options))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        (await StoredAsync(requester.Id)).Should().HaveCount(2).And.OnlyContain(n => n.Type == NotificationType.RequestDecided);
    }

    [Fact]
    public async Task Reporting_a_repair_notifies_staff()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var asset = await factory.Data.CreateAssetAsync(a =>
        {
            a.Status = ItAsset.Api.Modules.Assets.AssetStatus.InUse;
            a.HolderUserId = holder.Id;
        });
        var client = await factory.CreateClientForAsync(holder);

        var response = await client.PostAsJsonAsync("/api/v1/maintenance", new { assetId = asset.Id, symptom = "จอดับ" }, ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var note = (await StoredAsync(staff.Id)).Should().ContainSingle().Subject;
        note.Type.Should().Be(NotificationType.RepairReported);
        note.AssetId.Should().Be(asset.Id);
    }
}
