using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Seeding;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ItAsset.Api.Tests.Seeding;

[Collection(ApiCollection.Name)]
public class DevSeederTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task SeedAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DevSeeder>().SeedAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Seeds_expected_dataset()
    {
        await SeedAsync();

        await factory.ExecuteAsync(async db =>
        {
            (await db.Users.CountAsync()).Should().Be(3);
            (await db.AssetCategories.CountAsync()).Should().Be(6);
            (await db.Departments.CountAsync()).Should().Be(4);
            (await db.Locations.CountAsync()).Should().Be(4);
            (await db.Assets.CountAsync()).Should().Be(50);

            var sample = await db.Assets.AsNoTracking()
                .Include(a => a.Contract)
                .Include(a => a.Holder)
                .SingleAsync(a => a.SerialNumber == "4CE509C1PX");
            sample.AssetCode.Should().Be("IT-000001");
            sample.Contract!.ContractNo.Should().Be("จพ.(สบส.) 038/2568");
            sample.Holder!.Username.Should().Be("user");
            sample.Status.Should().Be(AssetStatus.InUse);
            sample.QrRaw.Should().Contain("หมายเลขเครื่อง");

            (await db.Assets.CountAsync(a => a.Status == AssetStatus.Spare && a.HolderUserId != null)).Should().Be(0);
            (await db.Assets.Select(a => a.Status).Distinct().CountAsync()).Should().Be(3);
        });
    }

    [Fact]
    public async Task Seeded_users_can_sign_in_without_changing_password()
    {
        await SeedAsync();

        foreach (var (username, role) in new[] { ("admin", UserRole.Admin), ("staff", UserRole.Staff), ("user", UserRole.User) })
        {
            var login = await factory.LoginAsync(factory.CreateApiClient(), username, DevSeeder.Password);
            var session = await login.ReadJsonAsync<ItAsset.Api.Modules.Auth.AuthResponse>();
            session.User.Role.Should().Be(role);
            session.User.MustChangePassword.Should().BeFalse();
        }
    }

    [Fact]
    public async Task Second_run_does_not_duplicate()
    {
        await SeedAsync();
        await SeedAsync();

        (await factory.QueryAsync(db => db.Assets.Count())).Should().Be(50);
    }

    [Fact]
    public async Task Does_nothing_when_users_already_exist()
    {
        await factory.CreateUserAsync(UserRole.Admin);

        await SeedAsync();

        (await factory.QueryAsync(db => db.Assets.Count())).Should().Be(0);
    }
}
