using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.MasterData.Departments;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.MasterData;

[Collection(ApiCollection.Name)]
public class DepartmentsTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Url = "/api/v1/departments";

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, SaveDepartmentRequest request) =>
        client.PostAsJsonAsync(Url, request, ApiJson.Options);

    private static async Task<PagedResult<DepartmentDto>> ListAsync(HttpClient client, string query = "") =>
        await (await client.GetAsync(Url + query)).ReadJsonAsync<PagedResult<DepartmentDto>>();

    [Fact]
    public async Task Update_department_with_missing_required_active_flag_returns_400_and_keeps_it_active()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var department = await factory.Data.CreateDepartmentAsync();

        var response = await staff.PutAsJsonAsync($"{Url}/{department.Id}", new { code = "D1", name = "ชื่อใหม่" }, ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var stored = await factory.QueryAsync(db => db.Departments.AsNoTracking().Single(d => d.Id == department.Id));
        stored.IsActive.Should().BeTrue();
        stored.Name.Should().Be(department.Name);
    }

    [Fact]
    public async Task Staff_can_create_list_update_delete()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);

        var created = await PostAsync(staff, new SaveDepartmentRequest(" IT ", "ฝ่ายไอที", true));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        created.Headers.Location.Should().NotBeNull();
        var department = await created.ReadJsonAsync<DepartmentDto>();
        department.Code.Should().Be("IT");

        (await ListAsync(staff)).Items.Should().ContainSingle(d => d.Id == department.Id);

        var updated = await staff.PutAsJsonAsync($"{Url}/{department.Id}", new SaveDepartmentRequest("IT", "ฝ่ายเทคโนโลยี", true), ApiJson.Options);
        updated.StatusCode.Should().Be(HttpStatusCode.OK);
        (await updated.ReadJsonAsync<DepartmentDto>()).Name.Should().Be("ฝ่ายเทคโนโลยี");

        (await staff.DeleteAsync($"{Url}/{department.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await staff.GetAsync($"{Url}/{department.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task User_role_can_read_but_not_write()
    {
        var department = await factory.Data.CreateDepartmentAsync();
        var user = await factory.CreateClientAsAsync(UserRole.User);

        (await user.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await user.GetAsync($"{Url}/{department.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PostAsync(user, new SaveDepartmentRequest("IT", "ฝ่ายไอที", true))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await user.PutAsJsonAsync($"{Url}/{department.Id}", new SaveDepartmentRequest("IT", "ฝ่ายไอที", true), ApiJson.Options))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await user.DeleteAsync($"{Url}/{department.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Anonymous_request_returns_401()
    {
        (await factory.CreateApiClient().GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Duplicate_code_returns_409()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        await factory.Data.CreateDepartmentAsync("IT");

        var response = await PostAsync(staff, new SaveDepartmentRequest("IT", "ซ้ำ", true));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be("รหัส 'IT' มีอยู่แล้ว");
    }

    [Fact]
    public async Task Update_may_keep_its_own_code()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var department = await factory.Data.CreateDepartmentAsync("IT");

        var response = await staff.PutAsJsonAsync($"{Url}/{department.Id}", new SaveDepartmentRequest("IT", "ชื่อใหม่", false), ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.ReadJsonAsync<DepartmentDto>()).IsActive.Should().BeFalse();
    }

    [Theory]
    [InlineData("", "ชื่อ", "code")]
    [InlineData("มีไทย", "ชื่อ", "code")]
    [InlineData("A23456789012345678901", "ชื่อ", "code")]
    [InlineData("IT", " ", "name")]
    public async Task Invalid_values_return_400(string code, string name, string field)
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);

        var response = await PostAsync(staff, new SaveDepartmentRequest(code, name, true));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey(field);
    }

    [Fact]
    public async Task List_hides_inactive_unless_requested()
    {
        var user = await factory.CreateClientAsAsync(UserRole.User);
        await factory.Data.CreateDepartmentAsync("ON");
        await factory.Data.CreateDepartmentAsync("OFF", isActive: false);

        (await ListAsync(user)).Items.Select(d => d.Code).Should().Equal("ON");
        (await ListAsync(user, "?includeInactive=true")).Items.Select(d => d.Code).Should().Equal("OFF", "ON");
    }

    [Fact]
    public async Task Search_matches_code_or_name()
    {
        var user = await factory.CreateClientAsAsync(UserRole.User);
        await factory.Data.CreateDepartmentAsync("IT", "ฝ่ายเทคโนโลยีสารสนเทศ");
        await factory.Data.CreateDepartmentAsync("HR", "ฝ่ายบุคคล");

        (await ListAsync(user, "?q=เทคโนโลยี")).Items.Select(d => d.Code).Should().Equal("IT");
        (await ListAsync(user, "?q=hr")).Items.Select(d => d.Code).Should().Equal("HR");
    }

    [Fact]
    public async Task List_is_paged()
    {
        var user = await factory.CreateClientAsAsync(UserRole.User);
        await factory.Data.CreateDepartmentAsync("A");
        await factory.Data.CreateDepartmentAsync("B");
        await factory.Data.CreateDepartmentAsync("C");

        var page = await ListAsync(user, "?page=2&pageSize=2");

        page.Total.Should().Be(3);
        page.Page.Should().Be(2);
        page.Items.Select(d => d.Code).Should().Equal("C");
    }

    [Fact]
    public async Task Deleting_department_used_by_user_returns_409()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var department = await factory.Data.CreateDepartmentAsync();
        var member = await factory.CreateUserAsync(UserRole.User);
        await factory.ExecuteAsync(async db =>
        {
            var row = await db.Users.SingleAsync(u => u.Id == member.Id);
            row.DepartmentId = department.Id;
            await db.SaveChangesAsync();
        });

        var response = await staff.DeleteAsync($"{Url}/{department.Id}");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.InUse);
    }
}
