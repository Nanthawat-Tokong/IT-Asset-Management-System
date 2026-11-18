using System.Net;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;

namespace ItAsset.Api.Tests.Auth;

/// <summary>Requests that overlap must not leave a session alive after an action meant to end it.</summary>
[Collection(ApiCollection.Name)]
public class SessionConcurrencyTests(ApiFactory factory) : IAsyncLifetime
{
    private const string NewPassword = "N3w-Passw0rd!";
    private const string ResetPassword = "AdminReset-1!";

    private RaceHost _host = null!;

    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        _host = new RaceHost(factory);
    }

    public async Task DisposeAsync() => await _host.DisposeAsync();

    private async Task<(User User, SignIn Session)> SignedInUserAsync(UserRole role = UserRole.Staff)
    {
        var user = await factory.CreateUserAsync(role);
        return (user, await _host.LoginAsync(user.Username));
    }

    [Fact]
    public async Task Refresh_in_flight_cannot_survive_a_password_change()
    {
        var (user, session) = await SignedInUserAsync();
        var gate = _host.Sql.Arm(RaceHost.InsertsRefreshToken);
        var refresh = _host.RefreshAsync(session.RefreshToken!);
        await gate.Reached;

        var change = _host.ChangePasswordAsync(session.AccessToken!, ApiFactory.DefaultPassword, NewPassword);
        await _host.WaitUntilBlockedAsync();
        gate.Open();

        var refreshed = await refresh;
        var changed = await change;
        refreshed.StatusCode.Should().Be(HttpStatusCode.OK);
        changed.StatusCode.Should().Be(HttpStatusCode.OK);
        (await _host.RefreshAsync(ApiFactory.RefreshCookieOf(refreshed))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _host.LiveTokenCountAsync(user.Id)).Should().Be(1, "only the session from the password change remains");
    }

    [Fact]
    public async Task New_session_stays_usable_after_a_refresh_was_cut_off_by_a_password_change()
    {
        var (user, session) = await SignedInUserAsync();
        var gate = _host.Sql.Arm(RaceHost.InsertsRefreshToken);
        var refresh = _host.RefreshAsync(session.RefreshToken!);
        await gate.Reached;

        var change = _host.ChangePasswordAsync(session.AccessToken!, ApiFactory.DefaultPassword, NewPassword);
        await _host.WaitUntilBlockedAsync();
        gate.Open();
        await refresh;
        var changed = await change;

        (await _host.LiveTokenCountAsync(user.Id)).Should().Be(1);
        (await _host.RefreshAsync(ApiFactory.RefreshCookieOf(changed))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refresh_in_flight_cannot_survive_deactivation()
    {
        var (_, admin) = await SignedInUserAsync(UserRole.Admin);
        var (user, session) = await SignedInUserAsync();
        var gate = _host.Sql.Arm(RaceHost.InsertsRefreshToken);
        var refresh = _host.RefreshAsync(session.RefreshToken!);
        await gate.Reached;

        var deactivate = _host.UpdateUserAsync(admin.AccessToken!, user.Id, user.FullName, "STAFF", isActive: false);
        await _host.WaitUntilBlockedAsync();
        gate.Open();

        var refreshed = await refresh;
        (await deactivate).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _host.LiveTokenCountAsync(user.Id)).Should().Be(0);

        (await _host.UpdateUserAsync(admin.AccessToken!, user.Id, user.FullName, "STAFF", isActive: true)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _host.RefreshAsync(ApiFactory.RefreshCookieOf(refreshed))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_in_flight_cannot_survive_an_admin_password_reset()
    {
        var (_, admin) = await SignedInUserAsync(UserRole.Admin);
        var (user, session) = await SignedInUserAsync();
        var gate = _host.Sql.Arm(RaceHost.InsertsRefreshToken);
        var refresh = _host.RefreshAsync(session.RefreshToken!);
        await gate.Reached;

        var reset = _host.ResetPasswordAsync(admin.AccessToken!, user.Id, ResetPassword);
        await _host.WaitUntilBlockedAsync();
        gate.Open();

        var refreshed = await refresh;
        (await reset).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await _host.RefreshAsync(ApiFactory.RefreshCookieOf(refreshed))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _host.LiveTokenCountAsync(user.Id)).Should().Be(0);
    }

    [Fact]
    public async Task Logout_during_a_refresh_ends_the_refreshed_session()
    {
        var (user, session) = await SignedInUserAsync();
        var gate = _host.Sql.Arm(RaceHost.InsertsRefreshToken);
        var refresh = _host.RefreshAsync(session.RefreshToken!);
        await gate.Reached;

        var logout = _host.LogoutAsync(session.RefreshToken!);
        await _host.WaitUntilBlockedAsync();
        gate.Open();

        var refreshed = await refresh;
        (await logout).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await _host.RefreshAsync(ApiFactory.RefreshCookieOf(refreshed))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _host.LiveTokenCountAsync(user.Id)).Should().Be(0);
    }

    [Fact]
    public async Task Logout_during_a_refresh_keeps_the_other_device_signed_in()
    {
        var (user, laptop) = await SignedInUserAsync();
        var phone = await _host.LoginAsync(user.Username);
        var gate = _host.Sql.Arm(RaceHost.InsertsRefreshToken);
        var refresh = _host.RefreshAsync(laptop.RefreshToken!);
        await gate.Reached;

        var logout = _host.LogoutAsync(laptop.RefreshToken!);
        await _host.WaitUntilBlockedAsync();
        gate.Open();
        await refresh;
        await logout;

        (await _host.RefreshAsync(phone.RefreshToken!)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refresh_that_loses_to_a_password_change_leaves_the_new_session_alive()
    {
        var (_, session) = await SignedInUserAsync();
        var gate = _host.Sql.Arm(RaceHost.LocksUser);
        var refresh = _host.RefreshAsync(session.RefreshToken!);
        await gate.Reached;

        var changed = await _host.ChangePasswordAsync(session.AccessToken!, ApiFactory.DefaultPassword, NewPassword);
        changed.StatusCode.Should().Be(HttpStatusCode.OK);
        gate.Open();

        (await refresh).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _host.RefreshAsync(ApiFactory.RefreshCookieOf(changed))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refresh_that_loses_to_logout_leaves_the_other_device_signed_in()
    {
        var (user, laptop) = await SignedInUserAsync();
        var phone = await _host.LoginAsync(user.Username);
        var gate = _host.Sql.Arm(RaceHost.LocksUser);
        var refresh = _host.RefreshAsync(laptop.RefreshToken!);
        await gate.Reached;

        (await _host.LogoutAsync(laptop.RefreshToken!)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        gate.Open();

        (await refresh).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _host.RefreshAsync(phone.RefreshToken!)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Password_change_in_flight_cannot_overwrite_an_admin_reset()
    {
        var (_, admin) = await SignedInUserAsync(UserRole.Admin);
        var (user, attacker) = await SignedInUserAsync();
        var gate = _host.Hasher.ArmHash(NewPassword);
        var change = _host.ChangePasswordAsync(attacker.AccessToken!, ApiFactory.DefaultPassword, NewPassword);
        await gate.Reached;

        (await _host.ResetPasswordAsync(admin.AccessToken!, user.Id, ResetPassword)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        gate.Open();

        (await change).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _host.LoginAsync(user.Username, ResetPassword)).Status.Should().Be(HttpStatusCode.OK);
        (await _host.LoginAsync(user.Username, NewPassword)).Status.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_in_flight_gets_no_session_after_a_password_change()
    {
        var (user, session) = await SignedInUserAsync();
        var gate = _host.Hasher.ArmVerify(ApiFactory.DefaultPassword);
        var login = _host.LoginRequestAsync(user.Username);
        await gate.Reached;

        (await _host.ChangePasswordAsync(session.AccessToken!, ApiFactory.DefaultPassword, NewPassword)).StatusCode.Should().Be(HttpStatusCode.OK);
        gate.Open();

        (await login).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _host.LiveTokenCountAsync(user.Id)).Should().Be(1);
    }

    [Fact]
    public async Task Login_in_flight_gets_no_session_after_deactivation()
    {
        var (_, admin) = await SignedInUserAsync(UserRole.Admin);
        var user = await factory.CreateUserAsync(UserRole.Staff);
        var gate = _host.Hasher.ArmVerify(ApiFactory.DefaultPassword);
        var login = _host.LoginRequestAsync(user.Username);
        await gate.Reached;

        (await _host.UpdateUserAsync(admin.AccessToken!, user.Id, user.FullName, "STAFF", isActive: false)).StatusCode.Should().Be(HttpStatusCode.OK);
        gate.Open();

        (await login).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _host.LiveTokenCountAsync(user.Id)).Should().Be(0);
    }

    [Fact]
    public async Task Reset_and_password_change_together_do_not_deadlock()
    {
        var (_, admin) = await SignedInUserAsync(UserRole.Admin);
        var (user, session) = await SignedInUserAsync();
        var gate = _host.Sql.Arm(RaceHost.RevokesRefreshTokens);
        var reset = _host.ResetPasswordAsync(admin.AccessToken!, user.Id, ResetPassword);
        await gate.Reached;

        var change = _host.ChangePasswordAsync(session.AccessToken!, ApiFactory.DefaultPassword, NewPassword);
        await _host.WaitUntilBlockedAsync();
        gate.Open();

        (await reset).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await change).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _host.LoginAsync(user.Username, ResetPassword)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Only_one_of_two_parallel_password_changes_succeeds()
    {
        var (user, session) = await SignedInUserAsync();

        var results = await Task.WhenAll(
            _host.ChangePasswordAsync(session.AccessToken!, ApiFactory.DefaultPassword, NewPassword),
            _host.ChangePasswordAsync(session.AccessToken!, ApiFactory.DefaultPassword, "An0ther-Passw0rd!"));

        results.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        results.Count(r => r.StatusCode == HttpStatusCode.BadRequest).Should().Be(1);
        (await _host.LiveTokenCountAsync(user.Id)).Should().Be(1);
    }

    [Fact]
    public async Task Parallel_resets_and_status_changes_finish_without_a_server_error()
    {
        var (_, admin) = await SignedInUserAsync(UserRole.Admin);
        var (user, session) = await SignedInUserAsync();

        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => (i % 3) switch
        {
            0 => _host.ResetPasswordAsync(admin.AccessToken!, user.Id, $"{ResetPassword}{i}"),
            1 => _host.UpdateUserAsync(admin.AccessToken!, user.Id, user.FullName, "STAFF", isActive: true),
            _ => _host.ChangePasswordAsync(session.AccessToken!, ApiFactory.DefaultPassword, $"{NewPassword}{i}"),
        }));

        results.Should().OnlyContain(r => (int)r.StatusCode < 500);
    }

    [Fact]
    public async Task Password_change_always_ends_a_session_that_keeps_refreshing()
    {
        for (var trial = 0; trial < 25; trial++)
        {
            var (user, session) = await SignedInUserAsync();
            var current = session.RefreshToken!;
            using var stop = new CancellationTokenSource();
            var attacker = Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    var response = await _host.RefreshAsync(current);
                    if (!response.IsSuccessStatusCode)
                    {
                        return;
                    }

                    current = ApiFactory.RefreshCookieOf(response);
                }
            });

            await Task.Delay(trial % 5);
            var changed = await _host.ChangePasswordAsync(session.AccessToken!, ApiFactory.DefaultPassword, NewPassword);
            await Task.Delay(3);
            await stop.CancelAsync();
            await attacker;

            changed.StatusCode.Should().Be(HttpStatusCode.OK);
            (await _host.LiveTokenCountAsync(user.Id)).Should().BeLessThanOrEqualTo(1, "only the session from the password change may remain");
            if (current != ApiFactory.RefreshCookieOf(changed))
            {
                (await _host.RefreshAsync(current)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            }
        }
    }
}
