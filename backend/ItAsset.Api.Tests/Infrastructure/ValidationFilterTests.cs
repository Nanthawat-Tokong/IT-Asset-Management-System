using System.Net;
using System.Net.Http.Json;
using FluentValidation;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ItAsset.Api.Tests.Infrastructure;

public class ValidationFilterTests : IAsyncLifetime
{
    public sealed record Sample(string SerialNumber);

    private sealed class SampleValidator : AbstractValidator<Sample>
    {
        public SampleValidator() => RuleFor(x => x.SerialNumber).NotEmpty().WithMessage("กรุณาระบุ");
    }

    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<IValidator<Sample>, SampleValidator>();
        builder.Services.ConfigureHttpJsonOptions(o => ApiJson.Configure(o.SerializerOptions));
        builder.Services.AddApiProblemDetails();

        _app = builder.Build();
        _app.MapPost("/samples", (Sample _) => Results.Ok()).WithValidation<Sample>();
        await _app.StartAsync();
        _client = _app.GetTestClient();
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task Invalid_body_returns_400_with_camelCase_field_errors()
    {
        var response = await _client.PostAsJsonAsync("/samples", new Sample(""), ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.ReadProblemAsync();
        problem.Detail.Should().Be(Messages.ValidationFailed);
        problem.Errors.Should().NotBeNull();
        problem.Errors!["serialNumber"].Should().Equal("กรุณาระบุ");
    }

    [Fact]
    public async Task Valid_body_reaches_the_handler()
    {
        var response = await _client.PostAsJsonAsync("/samples", new Sample("ABC"), ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
