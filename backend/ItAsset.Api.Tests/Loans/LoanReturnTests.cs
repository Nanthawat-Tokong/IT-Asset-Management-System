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
public class LoanReturnTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<(LoanRequest Loan, Asset Asset, User Borrower)> ApprovedLoanAsync(HttpClient staff)
    {
        var borrower = await factory.CreateUserAsync(UserRole.User);
        var asset = await factory.Data.CreateAssetAsync();
        var loan = new LoanRequest
        {
            RequesterId = borrower.Id,
            CategoryId = asset.CategoryId,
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
        (await staff.PostAsJsonAsync($"/api/v1/loan-requests/{loan.Id}/approve", new { assetId = asset.Id }, ApiJson.Options))
            .EnsureSuccessStatusCode();
        return (loan, asset, borrower);
    }

    private static Task<HttpResponseMessage> ReturnAsync(HttpClient client, Guid loanId, string? note = null) =>
        client.PostAsJsonAsync($"/api/v1/loan-requests/{loanId}/return", new { note }, ApiJson.Options);

    private Task<Asset> AssetAsync(Guid id) => factory.QueryAsync(db => db.Assets.AsNoTracking().Single(a => a.Id == id));

    [Fact]
    public async Task Return_puts_the_asset_back_to_spare_and_records_it()
    {
        var staffUser = await factory.CreateUserAsync(UserRole.Staff);
        var staff = await factory.CreateClientForAsync(staffUser);
        var (loan, asset, borrower) = await ApprovedLoanAsync(staff);

        var response = await ReturnAsync(staff, loan.Id, "สภาพดี");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.ReadJsonAsync<LoanRequestDto>()).Status.Should().Be(LoanStatus.Returned);
        var stored = await factory.QueryAsync(db => db.LoanRequests.AsNoTracking().Single(l => l.Id == loan.Id));
        stored.ReturnedAt.Should().NotBeNull();
        var updated = await AssetAsync(asset.Id);
        updated.Status.Should().Be(AssetStatus.Spare);
        updated.HolderUserId.Should().BeNull();
        var movements = await factory.QueryAsync(db => db.AssetMovements.AsNoTracking()
            .Where(m => m.AssetId == asset.Id && m.Type == MovementType.LoanReturn).ToList());
        var movement = movements.Should().ContainSingle().Subject;
        movement.FromHolderId.Should().Be(borrower.Id);
        movement.ToHolderId.Should().BeNull();
        movement.LoanRequestId.Should().Be(loan.Id);
        movement.PerformedBy.Should().Be(staffUser.Id);
    }

    [Fact]
    public async Task Only_an_approved_loan_can_be_returned()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var (loan, _, _) = await ApprovedLoanAsync(staff);
        (await ReturnAsync(staff, loan.Id)).EnsureSuccessStatusCode();

        var again = await ReturnAsync(staff, loan.Id);

        again.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await again.ReadProblemAsync()).Detail.Should().Be(Messages.InvalidRequestState);
        (await ReturnAsync(staff, Guid.NewGuid())).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("holder")]
    [InlineData("repair")]
    public async Task Return_is_refused_when_the_asset_was_changed_outside_the_loan(string change)
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var (loan, asset, _) = await ApprovedLoanAsync(staff);
        var other = await factory.CreateUserAsync(UserRole.User);
        await factory.ExecuteAsync(async db =>
        {
            var query = db.Assets.Where(a => a.Id == asset.Id);
            if (change == "holder")
            {
                await query.ExecuteUpdateAsync(s => s.SetProperty(a => a.HolderUserId, other.Id));
            }
            else
            {
                await query.ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, AssetStatus.Repair));
            }
        });

        var response = await ReturnAsync(staff, loan.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.InvalidAssetState);
        (await factory.QueryAsync(db => db.LoanRequests.AsNoTracking().Single(l => l.Id == loan.Id))).Status.Should().Be(LoanStatus.Approved);
    }

    [Fact]
    public async Task General_users_cannot_record_a_return()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var (loan, _, borrower) = await ApprovedLoanAsync(staff);
        var client = await factory.CreateClientForAsync(borrower);

        (await ReturnAsync(client, loan.Id)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
