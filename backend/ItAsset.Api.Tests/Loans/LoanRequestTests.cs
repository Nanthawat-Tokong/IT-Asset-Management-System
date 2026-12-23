using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Loans;
using ItAsset.Api.Modules.MasterData.Categories;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Loans;

[Collection(ApiCollection.Name)]
public class LoanRequestTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static DateOnly Today(ApiFactory factory) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(factory.Clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Asia/Bangkok")).DateTime);

    private Task<HttpResponseMessage> RequestAsync(
        HttpClient client, Guid categoryId, string purpose = "ใช้ในการอบรม", int startInDays = 1, int dueInDays = 3) =>
        client.PostAsJsonAsync("/api/v1/loan-requests", new
        {
            categoryId,
            purpose,
            startDate = Today(factory).AddDays(startInDays),
            dueDate = Today(factory).AddDays(dueInDays),
        }, ApiJson.Options);

    private Task<List<LoanRequest>> StoredAsync() => factory.QueryAsync(db => db.LoanRequests.AsNoTracking().ToList());

    [Theory]
    [InlineData(UserRole.User)]
    [InlineData(UserRole.Staff)]
    [InlineData(UserRole.Admin)]
    public async Task Every_role_can_request_a_loan(UserRole role)
    {
        var category = await factory.Data.CreateCategoryAsync();
        var user = await factory.CreateUserAsync(role);
        var client = await factory.CreateClientForAsync(user);

        var response = await RequestAsync(client, category.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var dto = await response.ReadJsonAsync<LoanRequestDto>();
        dto.Status.Should().Be(LoanStatus.Pending);
        dto.CategoryName.Should().Be(category.Name);
        var stored = (await StoredAsync()).Should().ContainSingle().Subject;
        stored.RequesterId.Should().Be(user.Id);
        stored.Status.Should().Be(LoanStatus.Pending);
        stored.AssetId.Should().BeNull();
    }

    [Fact]
    public async Task Loan_dates_must_have_a_christian_year()
    {
        var category = await factory.Data.CreateCategoryAsync();
        var client = await factory.CreateClientAsAsync(UserRole.User);

        // A Buddhist-era year (2569) typed as if it were the Christian year: the loan would never count as overdue.
        var response = await client.PostAsJsonAsync("/api/v1/loan-requests", new
        {
            categoryId = category.Id,
            purpose = "ใช้ในการอบรม",
            startDate = "2569-12-24",
            dueDate = "2569-12-31",
        }, ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await response.ReadProblemAsync()).Errors!;
        errors["startDate"].Should().Equal(Messages.ChristianYearRequired);
        errors["dueDate"].Should().Equal(Messages.ChristianYearRequired);
        (await StoredAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Request_needs_a_usable_hardware_category_and_valid_dates()
    {
        var category = await factory.Data.CreateCategoryAsync();
        var software = await factory.Data.CreateCategoryAsync("SW", CategoryKind.Software, null);
        var inactive = await factory.Data.CreateCategoryAsync("OLD", isActive: false);
        var client = await factory.CreateClientAsAsync(UserRole.User);

        (await RequestAsync(client, software.Id)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await RequestAsync(client, inactive.Id)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await RequestAsync(client, Guid.NewGuid())).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await RequestAsync(client, category.Id, startInDays: 3, dueInDays: 1)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await RequestAsync(client, category.Id, startInDays: -1, dueInDays: 2)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await RequestAsync(client, category.Id, purpose: "  ")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await RequestAsync(client, category.Id, purpose: new string('ก', LoanRules.MaxPurposeLength + 1))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await StoredAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task A_request_may_start_and_end_today()
    {
        var category = await factory.Data.CreateCategoryAsync();
        var client = await factory.CreateClientAsAsync(UserRole.User);

        (await RequestAsync(client, category.Id, startInDays: 0, dueInDays: 0)).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Deactivated_user_with_a_live_token_cannot_request()
    {
        var category = await factory.Data.CreateCategoryAsync();
        var user = await factory.CreateUserAsync(UserRole.User);
        var client = await factory.CreateClientForAsync(user);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false)));

        (await RequestAsync(client, category.Id)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await StoredAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Request_requires_sign_in()
    {
        (await factory.CreateApiClient().PostAsJsonAsync("/api/v1/loan-requests", new { }, ApiJson.Options))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Owner_can_cancel_a_pending_request()
    {
        var category = await factory.Data.CreateCategoryAsync();
        var client = await factory.CreateClientAsAsync(UserRole.User);
        var created = await (await RequestAsync(client, category.Id)).ReadJsonAsync<LoanRequestDto>();

        var response = await client.PostAsync($"/api/v1/loan-requests/{created.Id}/cancel", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await StoredAsync()).Single().Status.Should().Be(LoanStatus.Cancelled);
    }

    [Fact]
    public async Task Cancel_of_someone_elses_or_unknown_request_is_not_found()
    {
        var category = await factory.Data.CreateCategoryAsync();
        var owner = await factory.CreateClientAsAsync(UserRole.User);
        var other = await factory.CreateClientAsAsync(UserRole.Staff);
        var created = await (await RequestAsync(owner, category.Id)).ReadJsonAsync<LoanRequestDto>();

        (await other.PostAsync($"/api/v1/loan-requests/{created.Id}/cancel", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await other.PostAsync($"/api/v1/loan-requests/{Guid.NewGuid()}/cancel", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await StoredAsync()).Single().Status.Should().Be(LoanStatus.Pending);
    }

    [Fact]
    public async Task Cancel_is_refused_once_the_request_is_not_pending()
    {
        var category = await factory.Data.CreateCategoryAsync();
        var client = await factory.CreateClientAsAsync(UserRole.User);
        var created = await (await RequestAsync(client, category.Id)).ReadJsonAsync<LoanRequestDto>();
        await factory.ExecuteAsync(async db =>
            await db.LoanRequests.ExecuteUpdateAsync(s => s.SetProperty(l => l.Status, LoanStatus.Approved)));

        var response = await client.PostAsync($"/api/v1/loan-requests/{created.Id}/cancel", null);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.InvalidRequestState);
    }

    [Fact]
    public async Task My_requests_lists_only_my_own_newest_first()
    {
        var category = await factory.Data.CreateCategoryAsync();
        var me = await factory.CreateClientAsAsync(UserRole.User);
        var other = await factory.CreateClientAsAsync(UserRole.User);
        await RequestAsync(me, category.Id, purpose: "แรก");
        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await RequestAsync(me, category.Id, purpose: "สอง");
        await RequestAsync(other, category.Id, purpose: "ของคนอื่น");

        var page = await (await me.GetAsync("/api/v1/me/requests")).ReadJsonAsync<PagedResult<LoanRequestDto>>();

        page.Total.Should().Be(2);
        page.Items.Select(i => i.Purpose).Should().Equal("สอง", "แรก");
    }
}
