using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Loans;
using ItAsset.Api.Modules.Movements;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Loans;

[Collection(ApiCollection.Name)]
public class LoanDecisionTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<LoanRequest> PendingLoanAsync(User requester, Guid categoryId)
    {
        var loan = new LoanRequest
        {
            RequesterId = requester.Id,
            CategoryId = categoryId,
            Purpose = "ใช้งาน",
            StartDate = new DateOnly(2030, 1, 1),
            DueDate = new DateOnly(2030, 1, 5),
            Status = LoanStatus.Pending,
        };
        await factory.ExecuteAsync(async db =>
        {
            db.LoanRequests.Add(loan);
            await db.SaveChangesAsync();
        });
        return loan;
    }

    private static Task<HttpResponseMessage> ApproveAsync(HttpClient client, Guid loanId, Guid assetId, string? note = null) =>
        client.PostAsJsonAsync($"/api/v1/loan-requests/{loanId}/approve", new { assetId, note }, ApiJson.Options);

    private static Task<HttpResponseMessage> RejectAsync(HttpClient client, Guid loanId, string? note) =>
        client.PostAsJsonAsync($"/api/v1/loan-requests/{loanId}/reject", new { note }, ApiJson.Options);

    private Task<LoanRequest> LoanAsync(Guid id) => factory.QueryAsync(db => db.LoanRequests.AsNoTracking().Single(l => l.Id == id));

    private Task<Asset> AssetAsync(Guid id) => factory.QueryAsync(db => db.Assets.AsNoTracking().Single(a => a.Id == id));

    private Task<List<AssetMovement>> MovementsAsync(Guid assetId) =>
        factory.QueryAsync(db => db.AssetMovements.AsNoTracking().Where(m => m.AssetId == assetId).ToList());

    [Fact]
    public async Task Approve_loans_a_spare_asset_of_the_requested_category_to_the_requester()
    {
        var requester = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync();
        var loan = await PendingLoanAsync(requester, asset.CategoryId);
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);

        var response = await ApproveAsync(client, loan.Id, asset.Id, "รับได้ที่ห้อง IT");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var dto = await response.ReadJsonAsync<LoanRequestDto>();
        dto.Status.Should().Be(LoanStatus.Approved);
        dto.AssetCode.Should().Be(asset.AssetCode);
        var stored = await LoanAsync(loan.Id);
        stored.AssetId.Should().Be(asset.Id);
        stored.DecidedBy.Should().Be(staff.Id);
        stored.DecidedAt.Should().NotBeNull();
        stored.DecisionNote.Should().Be("รับได้ที่ห้อง IT");
        var updated = await AssetAsync(asset.Id);
        updated.Status.Should().Be(AssetStatus.InUse);
        updated.HolderUserId.Should().Be(requester.Id);
        var movement = (await MovementsAsync(asset.Id)).Should().ContainSingle().Subject;
        movement.Type.Should().Be(MovementType.LoanOut);
        movement.LoanRequestId.Should().Be(loan.Id);
        movement.ToHolderId.Should().Be(requester.Id);
        movement.PerformedBy.Should().Be(staff.Id);
    }

    [Fact]
    public async Task Approve_rejects_an_asset_that_is_not_available_or_of_another_category()
    {
        var requester = await factory.CreateUserAsync(UserRole.User);
        var inUse = await factory.Data.CreateAssetAsync(a => a.Status = AssetStatus.InUse);
        var otherCategory = await factory.Data.CreateCategoryAsync("NB");
        var wrong = await factory.Data.CreateAssetAsync(a => a.CategoryId = otherCategory.Id);
        var loan = await PendingLoanAsync(requester, inUse.CategoryId);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        foreach (var asset in new[] { inUse, wrong })
        {
            var response = await ApproveAsync(client, loan.Id, asset.Id);
            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await response.ReadProblemAsync()).Detail.Should().Be(Messages.AssetNotAvailable);
        }

        (await LoanAsync(loan.Id)).Status.Should().Be(LoanStatus.Pending);
    }

    [Fact]
    public async Task Approve_rejects_a_disposed_or_unknown_asset()
    {
        var requester = await factory.CreateUserAsync(UserRole.User);
        var disposed = await factory.Data.CreateAssetAsync(a => a.Status = AssetStatus.Disposed);
        var loan = await PendingLoanAsync(requester, disposed.CategoryId);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var response = await ApproveAsync(client, loan.Id, disposed.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.AssetDisposedLocked);
        (await ApproveAsync(client, loan.Id, Guid.NewGuid())).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(LoanStatus.Approved)]
    [InlineData(LoanStatus.Rejected)]
    [InlineData(LoanStatus.Cancelled)]
    [InlineData(LoanStatus.Returned)]
    public async Task Only_a_pending_request_can_be_decided(LoanStatus status)
    {
        var requester = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync();
        var loan = await PendingLoanAsync(requester, asset.CategoryId);
        await factory.ExecuteAsync(async db =>
            await db.LoanRequests.ExecuteUpdateAsync(s => s.SetProperty(l => l.Status, status)));
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        foreach (var response in new[] { await ApproveAsync(client, loan.Id, asset.Id), await RejectAsync(client, loan.Id, "ไม่ได้") })
        {
            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await response.ReadProblemAsync()).Detail.Should().Be(Messages.InvalidRequestState);
        }

        (await AssetAsync(asset.Id)).Status.Should().Be(AssetStatus.Spare);
    }

    [Fact]
    public async Task Approve_is_refused_when_the_requester_has_been_deactivated()
    {
        var requester = await factory.CreateUserAsync(UserRole.User, isActive: false);
        var asset = await factory.Data.CreateAssetAsync();
        var loan = await PendingLoanAsync(requester, asset.CategoryId);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var response = await ApproveAsync(client, loan.Id, asset.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.InvalidRequestState);
        (await AssetAsync(asset.Id)).Status.Should().Be(AssetStatus.Spare);
    }

    [Fact]
    public async Task Reject_needs_a_reason_and_records_the_decision()
    {
        var requester = await factory.CreateUserAsync(UserRole.User);
        var category = await factory.Data.CreateCategoryAsync();
        var loan = await PendingLoanAsync(requester, category.Id);
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);

        (await RejectAsync(client, loan.Id, null)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await RejectAsync(client, loan.Id, "  ")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await RejectAsync(client, loan.Id, "ไม่มีเครื่องว่าง")).StatusCode.Should().Be(HttpStatusCode.OK);

        var stored = await LoanAsync(loan.Id);
        stored.Status.Should().Be(LoanStatus.Rejected);
        stored.DecisionNote.Should().Be("ไม่มีเครื่องว่าง");
        stored.DecidedBy.Should().Be(staff.Id);
    }

    [Fact]
    public async Task Queue_lists_requests_for_staff_filtered_by_status()
    {
        var requester = await factory.CreateUserAsync(UserRole.User, fullName: "ผู้ขอ หนึ่ง");
        var category = await factory.Data.CreateCategoryAsync();
        await PendingLoanAsync(requester, category.Id);
        var done = await PendingLoanAsync(requester, category.Id);
        await factory.ExecuteAsync(async db =>
            await db.LoanRequests.Where(l => l.Id == done.Id).ExecuteUpdateAsync(s => s.SetProperty(l => l.Status, LoanStatus.Rejected)));
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var all = await (await client.GetAsync("/api/v1/loan-requests")).ReadJsonAsync<PagedResult<LoanRequestDto>>();
        var pending = await (await client.GetAsync("/api/v1/loan-requests?status=PENDING")).ReadJsonAsync<PagedResult<LoanRequestDto>>();

        all.Total.Should().Be(2);
        pending.Items.Should().ContainSingle().Which.RequesterName.Should().Be("ผู้ขอ หนึ่ง");
        (await client.GetAsync("/api/v1/loan-requests?status=NOPE")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task General_users_cannot_use_the_staff_endpoints()
    {
        var requester = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync();
        var loan = await PendingLoanAsync(requester, asset.CategoryId);
        var client = await factory.CreateClientForAsync(requester);

        (await client.GetAsync("/api/v1/loan-requests")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ApproveAsync(client, loan.Id, asset.Id)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await RejectAsync(client, loan.Id, "x")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Staff_demoted_after_sign_in_cannot_approve_with_the_old_token()
    {
        var requester = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync();
        var loan = await PendingLoanAsync(requester, asset.CategoryId);
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == staff.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.User)));

        (await ApproveAsync(client, loan.Id, asset.Id)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await LoanAsync(loan.Id)).Status.Should().Be(LoanStatus.Pending);
    }

    [Fact]
    public async Task Approving_one_request_twice_at_once_loans_only_one_asset()
    {
        var requester = await factory.CreateUserAsync(UserRole.User);
        var first = await factory.Data.CreateAssetAsync();
        var second = await factory.Data.CreateAssetAsync();
        var loan = await PendingLoanAsync(requester, first.CategoryId);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var responses = await Task.WhenAll(ApproveAsync(client, loan.Id, first.Id), ApproveAsync(client, loan.Id, second.Id));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        (await factory.QueryAsync(db => db.Assets.Count(a => a.Status == AssetStatus.InUse))).Should().Be(1);
    }

    [Fact]
    public async Task Two_requests_approved_with_the_same_asset_succeed_once()
    {
        var one = await factory.CreateUserAsync(UserRole.User);
        var two = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync();
        var loanOne = await PendingLoanAsync(one, asset.CategoryId);
        var loanTwo = await PendingLoanAsync(two, asset.CategoryId);
        var client = await factory.CreateClientAsAsync(UserRole.Staff);

        var responses = await Task.WhenAll(ApproveAsync(client, loanOne.Id, asset.Id), ApproveAsync(client, loanTwo.Id, asset.Id));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        (await MovementsAsync(asset.Id)).Should().ContainSingle();
    }

    [Fact]
    public async Task A_cancel_racing_an_approval_never_leaves_the_asset_loaned_on_a_cancelled_request()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        for (var attempt = 0; attempt < 8; attempt++)
        {
            await factory.ResetDatabaseAsync();
            var requester = await factory.CreateUserAsync(UserRole.User);
            var asset = await factory.Data.CreateAssetAsync();
            var loan = await PendingLoanAsync(requester, asset.CategoryId);
            staff = await factory.CreateClientAsAsync(UserRole.Staff);
            var owner = await factory.CreateClientForAsync(requester);

            await Task.WhenAll(ApproveAsync(staff, loan.Id, asset.Id), owner.PostAsync($"/api/v1/loan-requests/{loan.Id}/cancel", null));

            var stored = await LoanAsync(loan.Id);
            var updated = await AssetAsync(asset.Id);
            if (stored.Status == LoanStatus.Cancelled)
            {
                updated.Status.Should().Be(AssetStatus.Spare);
                stored.AssetId.Should().BeNull();
            }
            else
            {
                stored.Status.Should().Be(LoanStatus.Approved);
                updated.HolderUserId.Should().Be(requester.Id);
            }
        }
    }
}
