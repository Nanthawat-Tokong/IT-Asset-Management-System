using System.Net;
using ItAsset.Api.Modules.Auth;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Auth;

[Collection(ApiCollection.Name)]
public class AccountTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Url = "/api/v1/auth/account";

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Theory]
    [InlineData(UserRole.User)]
    [InlineData(UserRole.Staff)]
    [InlineData(UserRole.Admin)]
    public async Task Every_role_sees_its_own_account_with_department_and_email(UserRole role)
    {
        var department = await factory.Data.CreateDepartmentAsync();
        var user = await factory.CreateUserAsync(role, fullName: "สมหญิง ใจดี");
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s
                .SetProperty(u => u.DepartmentId, department.Id)
                .SetProperty(u => u.Email, "somying@example.org")));
        var client = await factory.CreateClientForAsync(user);

        var response = await client.GetAsync(Url);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var account = await response.ReadJsonAsync<AccountDto>();
        account.Username.Should().Be(user.Username);
        account.FullName.Should().Be("สมหญิง ใจดี");
        account.Role.Should().Be(role);
        account.DepartmentName.Should().Be(department.Name);
        account.Email.Should().Be("somying@example.org");
        account.IsDirectoryAccount.Should().BeFalse();
    }

    [Fact]
    public async Task A_user_without_department_or_email_gets_nulls()
    {
        var client = await factory.CreateClientAsAsync(UserRole.User);

        var account = await (await client.GetAsync(Url)).ReadJsonAsync<AccountDto>();

        account.DepartmentName.Should().BeNull();
        account.Email.Should().BeNull();
    }

    [Fact]
    public async Task Needs_sign_in()
    {
        (await factory.CreateApiClient().GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
