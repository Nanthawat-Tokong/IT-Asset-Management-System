using System.Net;
using System.Text;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Assets;

/// <summary>Writes must check the caller's current rights in the database, not only the role in an older token.</summary>
[Collection(ApiCollection.Name)]
public class StaleRightsWriteTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    public static TheoryData<string, string> Writes()
    {
        var id = Guid.NewGuid();
        var data = new TheoryData<string, string>();
        foreach (var path in new[] { "assets", "categories", "departments", "locations", "vendors", "contracts" })
        {
            data.Add("POST", $"/api/v1/{path}");
            data.Add("PUT", $"/api/v1/{path}/{id}");
        }

        foreach (var path in new[] { "categories", "departments", "locations", "vendors", "contracts" })
        {
            data.Add("DELETE", $"/api/v1/{path}/{id}");
        }

        data.Add("PUT", $"/api/v1/assets/{id}/license-key");
        return data;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpClient client, string method, string url)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (method != "DELETE")
        {
            request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        }

        return await client.SendAsync(request);
    }

    [Theory]
    [MemberData(nameof(Writes))]
    public async Task A_deactivated_staff_with_a_live_token_cannot_write(string method, string url)
    {
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == staff.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false)));

        (await SendAsync(client, method, url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [MemberData(nameof(Writes))]
    public async Task A_demoted_staff_with_a_live_token_cannot_write(string method, string url)
    {
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == staff.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.User)));

        (await SendAsync(client, method, url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
