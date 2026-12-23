using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Movements;

/// <summary>Every phase 2 endpoint against the role table (spec section 6), including tokens older than a change of rights.</summary>
[Collection(ApiCollection.Name)]
public class Phase2AuthorizationTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    public enum Who
    {
        Anonymous,
        User,
        Staff,
        Admin,
        DemotedStaff,
        DeactivatedStaff,
        MustChangePasswordStaff,
    }

    /// <summary>Endpoints only STAFF and ADMIN may use. Ids do not exist: a refused call must stop before looking them up.</summary>
    public static IEnumerable<object[]> StaffEndpoints()
    {
        var id = Guid.Empty;
        var routes = new (string Method, string Path)[]
        {
            ("POST", $"/api/v1/assets/{id}/assign"),
            ("POST", $"/api/v1/assets/{id}/unassign"),
            ("POST", $"/api/v1/assets/{id}/transfer"),
            ("GET", $"/api/v1/assets/{id}/movements"),
            ("GET", $"/api/v1/assets/{id}/maintenance"),
            ("GET", "/api/v1/loan-requests"),
            ("POST", $"/api/v1/loan-requests/{id}/approve"),
            ("POST", $"/api/v1/loan-requests/{id}/reject"),
            ("POST", $"/api/v1/loan-requests/{id}/return"),
            ("GET", "/api/v1/maintenance"),
            ("POST", "/api/v1/maintenance/preventive"),
            ("POST", $"/api/v1/maintenance/{id}/start"),
            ("POST", $"/api/v1/maintenance/{id}/send-to-vendor"),
            ("POST", $"/api/v1/maintenance/{id}/resolve"),
            ("POST", $"/api/v1/maintenance/{id}/cancel"),
            ("POST", $"/api/v1/maintenance/{id}/assign"),
            ("GET", "/api/v1/maintenance/assignees"),
        };
        foreach (var (method, path) in routes)
        {
            foreach (var who in new[] { Who.Anonymous, Who.User, Who.DemotedStaff, Who.DeactivatedStaff, Who.MustChangePasswordStaff })
            {
                yield return [method, path, who];
            }
        }
    }

    /// <summary>Endpoints every signed-in role may use, but only while the account is active.</summary>
    public static IEnumerable<object[]> SignedInEndpoints()
    {
        var id = Guid.Empty;
        var routes = new (string Method, string Path)[]
        {
            ("POST", "/api/v1/loan-requests"),
            ("POST", $"/api/v1/loan-requests/{id}/cancel"),
            ("GET", "/api/v1/loan-requests/handover-candidates"),
            ("GET", "/api/v1/loan-requests/handovers/incoming"),
            ("POST", $"/api/v1/loan-requests/{id}/handover"),
            ("POST", $"/api/v1/loan-requests/{id}/handover/cancel"),
            ("POST", $"/api/v1/loan-requests/{id}/handover/accept"),
            ("POST", $"/api/v1/loan-requests/{id}/handover/decline"),
            ("POST", "/api/v1/maintenance"),
            ("GET", "/api/v1/me/requests"),
            ("GET", "/api/v1/me/maintenance"),
        };
        foreach (var (method, path) in routes)
        {
            foreach (var who in new[] { Who.Anonymous, Who.DeactivatedStaff, Who.MustChangePasswordStaff })
            {
                yield return [method, path, who];
            }
        }
    }

    private async Task<HttpClient> ClientFor(Who who)
    {
        if (who == Who.Anonymous)
        {
            return factory.CreateApiClient();
        }

        var role = who switch
        {
            Who.User => UserRole.User,
            Who.Admin => UserRole.Admin,
            _ => UserRole.Staff,
        };
        var user = await factory.CreateUserAsync(role, mustChangePassword: false);
        var client = await factory.CreateClientForAsync(user);
        await factory.ExecuteAsync(async db =>
        {
            var query = db.Users.Where(u => u.Id == user.Id);
            switch (who)
            {
                case Who.DemotedStaff:
                    await query.ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.User));
                    break;
                case Who.DeactivatedStaff:
                    await query.ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));
                    break;
                case Who.MustChangePasswordStaff:
                    await query.ExecuteUpdateAsync(s => s.SetProperty(u => u.MustChangePassword, true));
                    break;
            }
        });
        return client;
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, string method, string path) =>
        method == "GET"
            ? client.GetAsync(path)
            : client.PostAsJsonAsync(path, ValidBody, ApiJson.Options);

    /// <summary>A body that passes validation for every endpoint, so only the authorization decides the answer.</summary>
    private static readonly object ValidBody = new
    {
        holderId = Guid.NewGuid(),
        toUserId = Guid.NewGuid(),
        assetId = Guid.NewGuid(),
        toLocationId = Guid.NewGuid(),
        categoryId = Guid.NewGuid(),
        note = "x",
        symptom = "x",
        resolution = "x",
        vendorTicketNo = "T-1",
        purpose = "x",
        performedOn = new DateOnly(2020, 1, 1),
        startDate = new DateOnly(2099, 1, 1),
        dueDate = new DateOnly(2099, 1, 2),
    };

    [Theory]
    [MemberData(nameof(StaffEndpoints))]
    public async Task Staff_only_endpoints_refuse_everyone_but_current_staff_and_admin(string method, string path, Who who)
    {
        var client = await ClientFor(who);

        var response = await SendAsync(client, method, path);

        response.StatusCode.Should().Be(who == Who.Anonymous ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden, $"{method} {path} as {who}");
    }

    [Theory]
    [MemberData(nameof(SignedInEndpoints))]
    public async Task Signed_in_endpoints_refuse_anonymous_deactivated_and_must_change_password(string method, string path, Who who)
    {
        var client = await ClientFor(who);

        var response = await SendAsync(client, method, path);

        response.StatusCode.Should().Be(who == Who.Anonymous ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden, $"{method} {path} as {who}");
    }

    [Theory]
    [InlineData(Who.Staff)]
    [InlineData(Who.Admin)]
    public async Task Current_staff_and_admin_pass_the_gate(Who who)
    {
        var client = await ClientFor(who);

        // The ids do not exist, so the call gets as far as the lookup: 404 (or 400 for a bad body), never 401/403.
        (await client.GetAsync($"/api/v1/assets/{Guid.Empty}/movements")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync("/api/v1/loan-requests")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/api/v1/maintenance")).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
