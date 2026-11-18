using System.Net;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;

namespace ItAsset.Api.Tests.Users;

/// <summary>An access token outlives a change of rights, so user management checks the database.</summary>
[Collection(ApiCollection.Name)]
public class UserAdminAuthorizationTests(ApiFactory factory) : IAsyncLifetime
{
    private const string BackdoorName = "backdoor";
    private const string NewPassword = "Hijacked-Pass1!";

    private RaceHost _host = null!;

    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        _host = new RaceHost(factory);
    }

    public async Task DisposeAsync() => await _host.DisposeAsync();

    private async Task<(User User, string Token)> AdminAsync()
    {
        var user = await factory.CreateUserAsync(UserRole.Admin);
        return (user, (await _host.LoginAsync(user.Username)).AccessToken!);
    }

    private Task<bool> BackdoorExistsAsync() => factory.QueryAsync(db => db.Users.Any(u => u.Username == BackdoorName));

    private static async Task ShouldBeForbiddenAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.Forbidden);
    }

    [Fact]
    public async Task Deactivated_admin_cannot_reactivate_their_own_account()
    {
        var (boss, bossToken) = await AdminAsync();
        var (rogue, rogueToken) = await AdminAsync();
        (await _host.UpdateUserAsync(bossToken, rogue.Id, rogue.FullName, "ADMIN", isActive: false)).StatusCode.Should().Be(HttpStatusCode.OK);

        await ShouldBeForbiddenAsync(await _host.UpdateUserAsync(rogueToken, rogue.Id, rogue.FullName, "ADMIN", isActive: true));

        (await factory.FindUserAsync(rogue.Id)).IsActive.Should().BeFalse();
        (await _host.LoginAsync(rogue.Username)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await factory.FindUserAsync(boss.Id)).IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task Demoted_admin_cannot_create_an_administrator()
    {
        var (_, bossToken) = await AdminAsync();
        var (rogue, rogueToken) = await AdminAsync();
        (await _host.UpdateUserAsync(bossToken, rogue.Id, rogue.FullName, "USER", isActive: true)).StatusCode.Should().Be(HttpStatusCode.OK);

        await ShouldBeForbiddenAsync(await _host.CreateUserAsync(rogueToken, BackdoorName, "ADMIN"));

        (await BackdoorExistsAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task Demoted_admin_cannot_reset_another_admins_password()
    {
        var (boss, bossToken) = await AdminAsync();
        var (rogue, rogueToken) = await AdminAsync();
        (await _host.UpdateUserAsync(bossToken, rogue.Id, rogue.FullName, "STAFF", isActive: true)).StatusCode.Should().Be(HttpStatusCode.OK);

        await ShouldBeForbiddenAsync(await _host.ResetPasswordAsync(rogueToken, boss.Id, NewPassword));

        (await _host.LoginAsync(boss.Username)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Demoted_admin_cannot_change_another_account()
    {
        var (boss, bossToken) = await AdminAsync();
        var (rogue, rogueToken) = await AdminAsync();
        (await _host.UpdateUserAsync(bossToken, rogue.Id, rogue.FullName, "USER", isActive: true)).StatusCode.Should().Be(HttpStatusCode.OK);

        await ShouldBeForbiddenAsync(await _host.UpdateUserAsync(rogueToken, boss.Id, boss.FullName, "USER", isActive: false));

        var stored = await factory.FindUserAsync(boss.Id);
        stored.Role.Should().Be(UserRole.Admin);
        stored.IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task Admin_whose_password_was_reset_cannot_manage_users_until_it_is_changed()
    {
        var (_, bossToken) = await AdminAsync();
        var (rogue, rogueToken) = await AdminAsync();
        (await _host.ResetPasswordAsync(bossToken, rogue.Id, NewPassword)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await ShouldBeForbiddenAsync(await _host.CreateUserAsync(rogueToken, BackdoorName, "ADMIN"));

        (await BackdoorExistsAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task Active_admin_can_still_manage_users()
    {
        var (_, token) = await AdminAsync();
        var target = await factory.CreateUserAsync(UserRole.User);

        (await _host.CreateUserAsync(token, "newstaff", "STAFF")).StatusCode.Should().Be(HttpStatusCode.Created);
        (await _host.UpdateUserAsync(token, target.Id, "ชื่อใหม่", "STAFF", isActive: true)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _host.ResetPasswordAsync(token, target.Id, NewPassword)).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Self_reactivation_in_flight_cannot_undo_a_deactivation()
    {
        var (_, bossToken) = await AdminAsync();
        var (rogue, rogueToken) = await AdminAsync();
        var gate = _host.Sql.Arm(RaceHost.UpdatesUser);
        var deactivate = _host.UpdateUserAsync(bossToken, rogue.Id, rogue.FullName, "ADMIN", isActive: false);
        await gate.Reached;

        var selfEnable = _host.UpdateUserAsync(rogueToken, rogue.Id, rogue.FullName, "ADMIN", isActive: true);
        await _host.WaitUntilBlockedAsync();
        gate.Open();

        (await deactivate).StatusCode.Should().Be(HttpStatusCode.OK);
        await ShouldBeForbiddenAsync(await selfEnable);
        (await factory.FindUserAsync(rogue.Id)).IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Change_that_finishes_first_is_still_followed_by_the_deactivation()
    {
        var (_, bossToken) = await AdminAsync();
        var (rogue, rogueToken) = await AdminAsync();
        var gate = _host.Sql.Arm(RaceHost.UpdatesUser);
        var rename = _host.UpdateUserAsync(rogueToken, rogue.Id, "ชื่อใหม่", "ADMIN", isActive: true);
        await gate.Reached;

        var deactivate = _host.UpdateUserAsync(bossToken, rogue.Id, "ชื่อใหม่", "ADMIN", isActive: false);
        await _host.WaitUntilBlockedAsync();
        gate.Open();

        (await rename).StatusCode.Should().Be(HttpStatusCode.OK);
        (await deactivate).StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.FindUserAsync(rogue.Id)).IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Create_in_flight_is_refused_when_the_admin_is_being_demoted()
    {
        var (_, bossToken) = await AdminAsync();
        var (rogue, rogueToken) = await AdminAsync();
        var gate = _host.Sql.Arm(RaceHost.UpdatesUser);
        var demote = _host.UpdateUserAsync(bossToken, rogue.Id, rogue.FullName, "USER", isActive: true);
        await gate.Reached;

        var create = _host.CreateUserAsync(rogueToken, BackdoorName, "ADMIN");
        await _host.WaitUntilBlockedAsync();
        gate.Open();

        (await demote).StatusCode.Should().Be(HttpStatusCode.OK);
        await ShouldBeForbiddenAsync(await create);
        (await BackdoorExistsAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task Two_admins_deactivating_each_other_leave_one_active()
    {
        for (var round = 0; round < 10; round++)
        {
            var (first, firstToken) = await AdminAsync();
            var (second, secondToken) = await AdminAsync();

            var results = await Task.WhenAll(
                _host.UpdateUserAsync(firstToken, second.Id, second.FullName, "ADMIN", isActive: false),
                _host.UpdateUserAsync(secondToken, first.Id, first.FullName, "ADMIN", isActive: false));

            results.Select(r => r.StatusCode).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.Forbidden]);
            var stillActive = (await factory.FindUserAsync(first.Id)).IsActive ^ (await factory.FindUserAsync(second.Id)).IsActive;
            stillActive.Should().BeTrue("exactly one of the two administrators must remain");
        }
    }
}
