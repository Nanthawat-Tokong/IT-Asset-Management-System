using System.Net;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Movements;

/// <summary>Every bulk endpoint, preview and execute, refuses every caller who is not an active staff member or admin.</summary>
[Collection(ApiCollection.Name)]
public class BulkAuthorizationTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    public static readonly TheoryData<string> Endpoints =
    [
        "transfer/preview", "transfer", "assign/preview", "assign", "unassign/preview", "unassign",
    ];

    /// <summary>A body that passes validation for the endpoint, so only authorization can refuse it.</summary>
    private async Task<object> ValidBodyAsync(string endpoint)
    {
        var asset = await factory.Data.CreateAssetAsync();
        if (endpoint.StartsWith("transfer", StringComparison.Ordinal))
        {
            var place = await factory.Data.CreateLocationAsync("L2");
            return new { assetIds = new[] { asset.Id }, toLocationId = place.Id };
        }

        if (endpoint.StartsWith("assign", StringComparison.Ordinal))
        {
            var holder = await factory.CreateUserAsync(UserRole.User);
            return new { assetIds = new[] { asset.Id }, holderId = holder.Id };
        }

        return new { assetIds = new[] { asset.Id } };
    }

    private Task<int> MovementCountAsync() => factory.QueryAsync(db => db.AssetMovements.Count());

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Anonymous_caller_gets_401(string endpoint)
    {
        var body = await ValidBodyAsync(endpoint);

        var response = await BulkPreviewTests.PostAsync(factory.CreateApiClient(), endpoint, body);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await MovementCountAsync()).Should().Be(0);
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Plain_user_gets_403(string endpoint)
    {
        var body = await ValidBodyAsync(endpoint);
        var user = await factory.CreateClientAsAsync(UserRole.User);

        var response = await BulkPreviewTests.PostAsync(user, endpoint, body);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MovementCountAsync()).Should().Be(0);
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Staff_disabled_after_signing_in_gets_403(string endpoint)
    {
        var body = await ValidBodyAsync(endpoint);
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == staff.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false)));

        var response = await BulkPreviewTests.PostAsync(client, endpoint, body);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MovementCountAsync()).Should().Be(0);
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Staff_who_must_change_password_gets_403(string endpoint)
    {
        var body = await ValidBodyAsync(endpoint);
        var client = await factory.CreateClientForAsync(await factory.CreateUserAsync(UserRole.Staff, mustChangePassword: true));

        var response = await BulkPreviewTests.PostAsync(client, endpoint, body);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MovementCountAsync()).Should().Be(0);
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Active_staff_and_admin_are_allowed(string endpoint)
    {
        foreach (var role in new[] { UserRole.Staff, UserRole.Admin })
        {
            await factory.ResetDatabaseAsync();
            var body = await ValidBodyAsync(endpoint);
            var client = await factory.CreateClientAsAsync(role);

            var response = await BulkPreviewTests.PostAsync(client, endpoint, body);

            response.StatusCode.Should().Be(HttpStatusCode.OK, $"{role} on {endpoint}");
        }
    }
}
