using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Attachments;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ItAsset.Api.Tests.Attachments;

/// <summary>
/// The server stops reading an upload once it passes the endpoint's limit, instead of taking the whole body
/// (up to the 30 MB server default) before the size check in the code runs. The test host does not enforce
/// request body limits, so the limits are checked on the endpoints themselves.
/// </summary>
[Collection(ApiCollection.Name)]
public class UploadLimitTests(ApiFactory factory)
{
    private const long FormOverhead = 64 * 1024;

    [Theory]
    [InlineData("/assets/{assetId:guid}/attachments", AttachmentsService.MaxFileBytes)]
    [InlineData("/contracts/{contractId:guid}/attachments", AttachmentsService.MaxFileBytes)]
    [InlineData("/assets/import", AssetImportService.MaxFileBytes)]
    public void An_upload_endpoint_refuses_a_body_much_larger_than_its_file_limit(string routeEnd, long maxFileBytes)
    {
        var endpoint = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText!.TrimEnd('/').EndsWith(routeEnd)
                && e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains("POST") == true);

        var limit = endpoint.Metadata.GetMetadata<IRequestSizeLimitMetadata>();

        limit.Should().NotBeNull();
        limit!.MaxRequestBodySize.Should().Be(maxFileBytes + FormOverhead);
    }
}
