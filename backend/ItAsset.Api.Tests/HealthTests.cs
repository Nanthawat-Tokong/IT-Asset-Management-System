using System.Net;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Tests.Infrastructure;

namespace ItAsset.Api.Tests;

[Collection(ApiCollection.Name)]
public class HealthTests(ApiFactory factory)
{
    private sealed record HealthBody(string Status, string Database);

    [Fact]
    public async Task Health_returns_ok_with_database_ok()
    {
        var client = factory.CreateApiClient();

        var response = await client.GetAsync("/api/v1/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.ReadJsonAsync<HealthBody>();
        body.Status.Should().Be("ok");
        body.Database.Should().Be("ok");
    }

    [Fact]
    public async Task Unknown_api_route_returns_problem_details_with_traceId()
    {
        var client = factory.CreateApiClient();

        var response = await client.GetAsync("/api/v1/does-not-exist");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.ReadProblemAsync();
        problem.Detail.Should().Be(Messages.NotFound);
        problem.TraceId.Should().NotBeNullOrWhiteSpace();
    }
}
