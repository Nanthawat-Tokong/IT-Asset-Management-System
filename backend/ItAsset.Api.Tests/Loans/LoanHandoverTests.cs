using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Loans;
using ItAsset.Api.Modules.Movements;
using ItAsset.Api.Modules.Notifications;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Loans;

/// <summary>A borrower hands a borrowed asset on to someone else, who accepts it: the loan moves to them.</summary>
[Collection(ApiCollection.Name)]
public class LoanHandoverTests(ApiFactory factory) : IAsyncLifetime
{
    private User _first = null!;
    private User _second = null!;
    private HttpClient _firstClient = null!;
    private HttpClient _secondClient = null!;
    private LoanRequest _loan = null!;
    private Asset _asset = null!;

    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        _first = await factory.CreateUserAsync(UserRole.User, fullName: "สมชาย ยืมก่อน");
        _second = await factory.CreateUserAsync(UserRole.User, fullName: "สมหญิง ยืมต่อ");
        _firstClient = await factory.CreateClientForAsync(_first);
        _secondClient = await factory.CreateClientForAsync(_second);
        _asset = await factory.Data.CreateAssetAsync();
        _loan = new LoanRequest
        {
            RequesterId = _first.Id,
            CategoryId = _asset.CategoryId,
            Purpose = "ประชุมนอกสถานที่",
            StartDate = new DateOnly(2026, 1, 1),
            DueDate = new DateOnly(2030, 1, 5),
            Status = LoanStatus.Pending,
        };
        await factory.ExecuteAsync(async db =>
        {
            db.LoanRequests.Add(_loan);
            await db.SaveChangesAsync();
        });
        (await staff.PostAsJsonAsync($"/api/v1/loan-requests/{_loan.Id}/approve", new { assetId = _asset.Id }, ApiJson.Options))
            .EnsureSuccessStatusCode();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private Task<HttpResponseMessage> OfferAsync(HttpClient client, Guid toUserId, string? note = "ส่งต่อให้ใช้ต่อ") =>
        client.PostAsJsonAsync($"/api/v1/loan-requests/{_loan.Id}/handover", new { toUserId, note }, ApiJson.Options);

    private Task<HttpResponseMessage> PostAsync(HttpClient client, string action) =>
        client.PostAsync($"/api/v1/loan-requests/{_loan.Id}/handover/{action}", null);

    private Task<LoanRequest> LoanAsync(Guid id) => factory.QueryAsync(db => db.LoanRequests.AsNoTracking().Single(l => l.Id == id));

    [Fact]
    public async Task The_borrower_offers_the_asset_and_the_other_person_is_told()
    {
        var response = await OfferAsync(_firstClient, _second.Id);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await response.ReadJsonAsync<LoanRequestDto>()).HandoverToName.Should().Be("สมหญิง ยืมต่อ");
        var notice = await factory.QueryAsync(db => db.Notifications.AsNoTracking().Single(n => n.UserId == _second.Id));
        notice.Type.Should().Be(NotificationType.LoanHandover);
        notice.Message.Should().Contain("สมชาย ยืมก่อน").And.Contain(_asset.AssetCode);

        var incoming = JsonNode.Parse(await _secondClient.GetStringAsync("/api/v1/loan-requests/handovers/incoming"))!.AsArray();
        var offer = incoming.Should().ContainSingle().Subject!;
        ((string)offer["loanId"]!).Should().Be(_loan.Id.ToString());
        ((string)offer["fromName"]!).Should().Be("สมชาย ยืมก่อน");
        ((string)offer["assetCode"]!).Should().Be(_asset.AssetCode);
        ((string)offer["note"]!).Should().Be("ส่งต่อให้ใช้ต่อ");
    }

    [Fact]
    public async Task Accepting_moves_the_loan_the_asset_and_the_history_to_the_new_borrower()
    {
        (await OfferAsync(_firstClient, _second.Id)).EnsureSuccessStatusCode();

        var response = await PostAsync(_secondClient, "accept");

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var created = await response.ReadJsonAsync<LoanRequestDto>();
        created.Status.Should().Be(LoanStatus.Approved);
        created.RequesterName.Should().Be("สมหญิง ยืมต่อ");
        created.AssetCode.Should().Be(_asset.AssetCode);
        created.DueDate.Should().Be(new DateOnly(2030, 1, 5));

        var old = await LoanAsync(_loan.Id);
        old.Status.Should().Be(LoanStatus.HandedOver);
        old.ReturnedAt.Should().NotBeNull();
        var next = await LoanAsync(created.Id);
        next.HandedOverFromId.Should().Be(_loan.Id);

        var asset = await factory.QueryAsync(db => db.Assets.AsNoTracking().Single(a => a.Id == _asset.Id));
        asset.HolderUserId.Should().Be(_second.Id);
        asset.Status.Should().Be(AssetStatus.InUse);

        var movement = (await factory.QueryAsync(db => db.AssetMovements.AsNoTracking()
            .Where(m => m.AssetId == _asset.Id && m.Type == MovementType.LoanHandover).ToList())).Should().ContainSingle().Subject;
        movement.FromHolderId.Should().Be(_first.Id);
        movement.ToHolderId.Should().Be(_second.Id);
        movement.LoanRequestId.Should().Be(created.Id);
        movement.PerformedBy.Should().Be(_second.Id);

        // The first borrower and the staff both hear about it.
        (await factory.QueryAsync(db => db.Notifications.Count(n => n.UserId == _first.Id && n.Type == NotificationType.LoanHandover)))
            .Should().Be(1);
        (await factory.QueryAsync(db => db.Notifications.Count(n => n.Type == NotificationType.LoanHandover && n.UserId != _first.Id && n.UserId != _second.Id)))
            .Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task The_new_borrower_is_returned_by_staff_like_any_loan()
    {
        (await OfferAsync(_firstClient, _second.Id)).EnsureSuccessStatusCode();
        var created = await (await PostAsync(_secondClient, "accept")).ReadJsonAsync<LoanRequestDto>();
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);

        (await staff.PostAsJsonAsync($"/api/v1/loan-requests/{created.Id}/return", new { note = (string?)null }, ApiJson.Options))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await staff.PostAsJsonAsync($"/api/v1/loan-requests/{_loan.Id}/return", new { note = (string?)null }, ApiJson.Options))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Declining_leaves_the_loan_with_the_first_borrower_and_tells_them()
    {
        (await OfferAsync(_firstClient, _second.Id)).EnsureSuccessStatusCode();

        (await PostAsync(_secondClient, "decline")).StatusCode.Should().Be(HttpStatusCode.OK);

        var loan = await LoanAsync(_loan.Id);
        loan.Status.Should().Be(LoanStatus.Approved);
        loan.HandoverToId.Should().BeNull();
        (await factory.QueryAsync(db => db.Notifications.Count(n => n.UserId == _first.Id && n.Type == NotificationType.LoanHandover)))
            .Should().Be(1);
        JsonNode.Parse(await _secondClient.GetStringAsync("/api/v1/loan-requests/handovers/incoming"))!.AsArray().Should().BeEmpty();
    }

    [Fact]
    public async Task The_borrower_can_take_the_offer_back_before_it_is_accepted()
    {
        (await OfferAsync(_firstClient, _second.Id)).EnsureSuccessStatusCode();

        (await PostAsync(_firstClient, "cancel")).StatusCode.Should().Be(HttpStatusCode.OK);

        (await LoanAsync(_loan.Id)).HandoverToId.Should().BeNull();
        (await PostAsync(_secondClient, "accept")).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Only_the_borrower_offers_and_only_the_named_person_answers()
    {
        var stranger = await factory.CreateClientAsAsync(UserRole.User);

        (await OfferAsync(stranger, _second.Id)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await OfferAsync(_firstClient, _second.Id)).EnsureSuccessStatusCode();
        (await PostAsync(stranger, "accept")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await PostAsync(_firstClient, "accept")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await PostAsync(stranger, "cancel")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task An_offer_to_oneself_an_inactive_person_or_twice_is_refused()
    {
        var inactive = await factory.CreateUserAsync(UserRole.User, isActive: false);

        (await OfferAsync(_firstClient, _first.Id)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await OfferAsync(_firstClient, inactive.Id)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await OfferAsync(_firstClient, _second.Id)).EnsureSuccessStatusCode();
        (await OfferAsync(_firstClient, _second.Id)).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task A_loan_that_is_not_out_cannot_be_offered()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        (await staff.PostAsJsonAsync($"/api/v1/loan-requests/{_loan.Id}/return", new { note = (string?)null }, ApiJson.Options))
            .EnsureSuccessStatusCode();

        (await OfferAsync(_firstClient, _second.Id)).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task A_return_by_staff_withdraws_a_waiting_offer()
    {
        (await OfferAsync(_firstClient, _second.Id)).EnsureSuccessStatusCode();
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        (await staff.PostAsJsonAsync($"/api/v1/loan-requests/{_loan.Id}/return", new { note = (string?)null }, ApiJson.Options))
            .EnsureSuccessStatusCode();

        JsonNode.Parse(await _secondClient.GetStringAsync("/api/v1/loan-requests/handovers/incoming"))!.AsArray().Should().BeEmpty();
        (await PostAsync(_secondClient, "accept")).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task The_borrower_finds_the_other_person_by_name_among_active_users_only()
    {
        await factory.CreateUserAsync(UserRole.User, fullName: "สมหญิง ลาออกแล้ว", isActive: false);

        var found = JsonNode.Parse(await _firstClient.GetStringAsync("/api/v1/loan-requests/handover-candidates?q=สมหญิง"))!.AsArray();

        found.Select(u => (string)u!["fullName"]!).Should().Equal("สมหญิง ยืมต่อ");
        found[0]!.AsObject().Select(p => p.Key).Should().BeEquivalentTo("id", "fullName", "departmentName");
        JsonNode.Parse(await _firstClient.GetStringAsync("/api/v1/loan-requests/handover-candidates?q=สมชาย"))!.AsArray()
            .Should().BeEmpty("the borrower is not offered to themselves");
    }
}
