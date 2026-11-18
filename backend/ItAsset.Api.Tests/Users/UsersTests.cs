using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Auth;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Users;

[Collection(ApiCollection.Name)]
public class UsersTests(ApiFactory factory) : IAsyncLifetime
{
    private const string InitialPassword = "Start-Pass1";

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static CreateUserRequest NewUser(string username = "somchai", string password = InitialPassword, Guid? departmentId = null) =>
        new(username, "สมชาย ใจดี", "  ", UserRole.User, departmentId, password);

    private static UpdateUserRequest UpdateOf(User user, UserRole? role = null, bool? isActive = null) =>
        new(user.FullName, user.Email, role ?? user.Role, user.DepartmentId, isActive ?? user.IsActive);

    private static Task<HttpResponseMessage> CreateAsync(HttpClient client, CreateUserRequest request) =>
        client.PostAsJsonAsync("/api/v1/users", request, ApiJson.Options);

    private static Task<HttpResponseMessage> UpdateAsync(HttpClient client, Guid id, UpdateUserRequest request) =>
        client.PutAsJsonAsync($"/api/v1/users/{id}", request, ApiJson.Options);

    [Fact]
    public async Task Create_user_with_missing_required_role_returns_400_and_creates_nothing()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        var response = await admin.PostAsJsonAsync(
            "/api/v1/users",
            new { username = "norole", fullName = "ไม่ระบุบทบาท", initialPassword = InitialPassword },
            ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.ValidationFailed);
        (await factory.QueryAsync(db => db.Users.Any(u => u.Username == "norole"))).Should().BeFalse();
    }

    [Theory]
    [InlineData("role")]
    [InlineData("isActive")]
    public async Task Update_user_with_missing_required_field_returns_400_and_changes_nothing(string missing)
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var user = await factory.CreateUserAsync(UserRole.User);
        var body = new Dictionary<string, object?> { ["fullName"] = "ชื่อใหม่", ["role"] = "USER", ["isActive"] = true };
        body.Remove(missing);

        var response = await admin.PutAsJsonAsync($"/api/v1/users/{user.Id}", body, ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var stored = await factory.FindUserAsync(user.Id);
        stored.Role.Should().Be(UserRole.User);
        stored.IsActive.Should().BeTrue();
        stored.FullName.Should().Be(user.FullName);
    }

    [Fact]
    public async Task Admin_creates_user_who_must_change_password()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        var response = await CreateAsync(admin, NewUser("  SomChai "));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location.Should().NotBeNull();
        var created = await response.ReadJsonAsync<UserDto>();
        created.Username.Should().Be("somchai");
        created.Email.Should().BeNull();
        var login = await factory.LoginAsync(factory.CreateApiClient(), "somchai", InitialPassword);
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        (await login.ReadJsonAsync<AuthResponse>()).User.MustChangePassword.Should().BeTrue();
    }

    [Fact]
    public async Task Duplicate_username_case_insensitive_returns_409()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        await CreateAsync(admin, NewUser("Somchai"));

        var response = await CreateAsync(admin, NewUser("somchai"));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be("ชื่อผู้ใช้นี้มีอยู่แล้ว");
    }

    [Fact]
    public async Task Invalid_create_returns_400_field_errors()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        var badUsername = await CreateAsync(admin, NewUser("a b"));
        badUsername.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await badUsername.ReadProblemAsync()).Errors.Should().ContainKey("username");

        var badPassword = await CreateAsync(admin, NewUser(password: "1234567"));
        badPassword.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await badPassword.ReadProblemAsync()).Errors.Should().ContainKey("initialPassword");

        var badDepartment = await CreateAsync(admin, NewUser(departmentId: Guid.NewGuid()));
        badDepartment.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await badDepartment.ReadProblemAsync()).Errors!["departmentId"].Should().Equal("ไม่พบหน่วยงานที่เลือกหรือถูกปิดใช้งาน");
    }

    [Theory]
    [InlineData(UserRole.Staff)]
    [InlineData(UserRole.User)]
    public async Task Non_admins_get_403_on_admin_user_endpoints(UserRole role)
    {
        var client = await factory.CreateClientAsAsync(role);
        var target = await factory.CreateUserAsync(UserRole.User);

        (await client.GetAsync("/api/v1/users")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await client.GetAsync($"/api/v1/users/{target.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CreateAsync(client, NewUser())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await UpdateAsync(client, target.Id, UpdateOf(target, UserRole.Admin))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var reset = await client.PostAsJsonAsync($"/api/v1/users/{target.Id}/reset-password", new ResetPasswordRequest(InitialPassword), ApiJson.Options);
        reset.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task List_filters_and_sorts_by_username()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        await factory.CreateUserAsync(UserRole.Staff, "zeta", fullName: "เจ้าหน้าที่ ซี");
        await factory.CreateUserAsync(UserRole.Staff, "alpha", fullName: "เจ้าหน้าที่ เอ");
        await factory.CreateUserAsync(UserRole.Staff, "off", fullName: "เจ้าหน้าที่ ปิด", isActive: false);

        var page = await (await admin.GetAsync("/api/v1/users?q=เจ้าหน้าที่&role=STAFF&isActive=true"))
            .ReadJsonAsync<PagedResult<UserDto>>();

        page.Total.Should().Be(2);
        page.Items.Select(u => u.Username).Should().Equal("alpha", "zeta");
    }

    [Fact]
    public async Task List_treats_percent_sign_as_plain_text()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        await factory.CreateUserAsync(UserRole.User, "alpha");

        var page = await (await admin.GetAsync("/api/v1/users?q=%25")).ReadJsonAsync<PagedResult<UserDto>>();

        page.Total.Should().Be(0);
    }

    [Fact]
    public async Task List_with_unknown_role_returns_400()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        var response = await admin.GetAsync("/api/v1/users?role=BOSS");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey("role");
    }

    [Fact]
    public async Task Admin_cannot_demote_or_deactivate_self()
    {
        var self = await factory.CreateUserAsync(UserRole.Admin);
        var admin = await factory.CreateClientForAsync(self);

        var demote = await UpdateAsync(admin, self.Id, UpdateOf(self, UserRole.Staff));
        demote.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await demote.ReadProblemAsync()).Detail.Should().Be(Messages.CannotChangeSelf);

        var deactivate = await UpdateAsync(admin, self.Id, UpdateOf(self, isActive: false));
        deactivate.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await deactivate.ReadProblemAsync()).Detail.Should().Be(Messages.CannotChangeSelf);
    }

    [Fact]
    public async Task Role_change_writes_ROLE_CHANGE_audit()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var target = await factory.CreateUserAsync(UserRole.User);

        (await UpdateAsync(admin, target.Id, UpdateOf(target, UserRole.Staff))).StatusCode.Should().Be(HttpStatusCode.OK);

        var audit = await factory.QueryAsync(db => db.AuditLogs.AsNoTracking().Single(a => a.Action == AuditAction.RoleChange));
        audit.EntityId.Should().Be(target.Id.ToString());
        JsonNode.Parse(audit.Before!)!["role"]!.GetValue<string>().Should().Be("USER");
        JsonNode.Parse(audit.After!)!["role"]!.GetValue<string>().Should().Be("STAFF");
    }

    [Fact]
    public async Task Deactivated_user_cannot_refresh_or_login()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var target = await factory.CreateUserAsync(UserRole.User);
        var token = ApiFactory.RefreshCookieOf(await factory.LoginAsync(factory.CreateApiClient(), target.Username));

        (await UpdateAsync(admin, target.Id, UpdateOf(target, isActive: false))).StatusCode.Should().Be(HttpStatusCode.OK);

        (await factory.RefreshAsync(token)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await factory.LoginAsync(factory.CreateApiClient(), target.Username)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Reset_password_revokes_sessions_unlocks_and_requires_change()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var target = await factory.CreateUserAsync(UserRole.User);
        var token = ApiFactory.RefreshCookieOf(await factory.LoginAsync(factory.CreateApiClient(), target.Username));
        await factory.ExecuteAsync(async db =>
        {
            var row = await db.Users.SingleAsync(u => u.Id == target.Id);
            row.LockedUntil = factory.Clock.Now.AddMinutes(10);
            await db.SaveChangesAsync();
        });

        var reset = await admin.PostAsJsonAsync($"/api/v1/users/{target.Id}/reset-password", new ResetPasswordRequest(InitialPassword), ApiJson.Options);

        reset.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await factory.RefreshAsync(token)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var login = await factory.LoginAsync(factory.CreateApiClient(), target.Username, InitialPassword);
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        (await login.ReadJsonAsync<AuthResponse>()).User.MustChangePassword.Should().BeTrue();
    }

    [Fact]
    public async Task Lookup_returns_active_matches_for_staff_only()
    {
        for (var i = 0; i < 25; i++)
        {
            await factory.CreateUserAsync(UserRole.User, $"user{i:00}", fullName: $"สมศรี {i}");
        }

        var inactive = await factory.CreateUserAsync(UserRole.User, "aaa-off", fullName: "สมปอง ปิดแล้ว", isActive: false);
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var user = await factory.CreateClientAsAsync(UserRole.User);

        var found = await (await staff.GetAsync("/api/v1/users/lookup?q=สม")).ReadJsonAsync<List<UserLookupDto>>();

        found.Should().HaveCount(20);
        found.Should().NotContain(u => u.Id == inactive.Id);
        (await user.GetAsync("/api/v1/users/lookup?q=สม")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
