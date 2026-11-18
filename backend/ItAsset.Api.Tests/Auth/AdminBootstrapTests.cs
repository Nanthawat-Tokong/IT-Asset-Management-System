using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ItAsset.Api.Tests.Auth;

[Collection(ApiCollection.Name)]
public class AdminBootstrapTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task<List<User>> StartHostAndReadUsersAsync(WebApplicationFactory<Program> baseFactory)
    {
        await using var host = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Bootstrap:AdminUsername", "Admin");
            builder.UseSetting("Bootstrap:AdminPassword", "ChangeMe123!");
        });

        using var scope = host.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.AsNoTracking().ToListAsync();
    }

    [Fact]
    public async Task Bootstraps_admin_when_no_users_exist()
    {
        var users = await StartHostAndReadUsersAsync(factory);

        var admin = users.Should().ContainSingle().Subject;
        admin.Username.Should().Be("admin");
        admin.Role.Should().Be(UserRole.Admin);
        admin.MustChangePassword.Should().BeTrue();
        admin.PasswordHash.Should().NotContain("ChangeMe123!");
    }

    [Fact]
    public async Task Does_not_bootstrap_when_users_exist()
    {
        var existing = await factory.CreateUserAsync(UserRole.User);

        var users = await StartHostAndReadUsersAsync(factory);

        users.Should().ContainSingle().Which.Id.Should().Be(existing.Id);
    }
}
