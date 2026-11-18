using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Audit;
using ItAsset.Api.Modules.MasterData.Departments;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;

namespace ItAsset.Api.Tests.Audit;

[Collection(ApiCollection.Name)]
public class AuditLogQueryTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Url = "/api/v1/audit-logs";

    private HttpClient _admin = null!;

    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        _admin = await factory.CreateClientAsAsync(UserRole.Admin);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<PagedResult<AuditLogDto>> ListAsync(string query)
    {
        var response = await _admin.GetAsync(Url + query);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.ReadJsonAsync<PagedResult<AuditLogDto>>();
    }

    private async Task<DepartmentDto> CreateDepartmentAsync(string code)
    {
        var response = await _admin.PostAsJsonAsync("/api/v1/departments", new SaveDepartmentRequest(code, "ฝ่าย", true), ApiJson.Options);
        return await response.ReadJsonAsync<DepartmentDto>();
    }

    [Fact]
    public async Task Admin_sees_entity_history_newest_first()
    {
        var department = await CreateDepartmentAsync("IT");
        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await _admin.PutAsJsonAsync($"/api/v1/departments/{department.Id}", new SaveDepartmentRequest("IT", "ชื่อใหม่", true), ApiJson.Options);

        var page = await ListAsync($"?entityType=Department&entityId={department.Id}");

        page.Items.Select(a => a.Action).Should().Equal(AuditAction.Update, AuditAction.Create);
        page.Items.Should().OnlyContain(a => !string.IsNullOrEmpty(a.UserFullName));
        page.Items[0].After!.Value.GetProperty("name").GetString().Should().Be("ชื่อใหม่");
        page.Items[1].Before.Should().BeNull();
    }

    [Fact]
    public async Task Filter_by_action()
    {
        await factory.LoginAsync(factory.CreateApiClient(), "nobody", "Wrong-pass1");

        var page = await ListAsync("?action=LOGIN_FAILED");

        page.Items.Should().ContainSingle().Which.Action.Should().Be(AuditAction.LoginFailed);
        page.Items[0].UserFullName.Should().BeNull();
    }

    [Fact]
    public async Task Filter_by_user()
    {
        var user = await factory.CreateUserAsync(UserRole.User);
        await factory.CreateClientForAsync(user);

        var page = await ListAsync($"?userId={user.Id}");

        page.Items.Should().ContainSingle().Which.Action.Should().Be(AuditAction.LoginSuccess);
    }

    [Fact]
    public async Task Date_range_filter_includes_from_and_excludes_to()
    {
        await CreateDepartmentAsync("OLD");
        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var from = factory.Clock.Now;
        var inside = await CreateDepartmentAsync("IN");
        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var to = factory.Clock.Now;
        await CreateDepartmentAsync("OUT");

        var query = $"?entityType=Department&from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}";
        var page = await ListAsync(query);

        page.Items.Should().ContainSingle().Which.EntityId.Should().Be(inside.Id.ToString());
    }

    [Fact]
    public async Task Unknown_action_returns_400()
    {
        var response = await _admin.GetAsync($"{Url}?action=NOPE");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey("action");
    }

    [Theory]
    [InlineData(UserRole.Staff)]
    [InlineData(UserRole.User)]
    public async Task Non_admins_get_403(UserRole role)
    {
        var client = await factory.CreateClientAsAsync(role);

        (await client.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
