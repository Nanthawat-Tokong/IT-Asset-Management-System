using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Http;
using Microsoft.AspNetCore.Mvc;

namespace ItAsset.Api.Modules.Attachments;

public static class AttachmentsEndpoints
{
    public static IServiceCollection AddAttachmentsModule(this IServiceCollection services)
    {
        services.AddOptions<AttachmentOptions>().BindConfiguration(AttachmentOptions.Section);
        services.AddScoped<LegacyAttachmentImporter>();
        services.AddScoped<AttachmentsService>();
        return services;
    }

    public static RouteGroupBuilder MapAttachmentsEndpoints(this RouteGroupBuilder api)
    {
        var staff = api.MapGroup("/assets/{assetId:guid}/attachments").WithTags("Attachments").RequireAuthorization(Policies.Staff);

        staff.MapGet("/", async (Guid assetId, AttachmentsService attachments, CancellationToken ct) =>
            Results.Ok(await attachments.ListAsync(assetId, ct)));

        // Bearer tokens, not cookies, authorise uploads, so the form needs no antiforgery token.
        staff.MapPost("/", async (Guid assetId, IFormFile? file, AttachmentsService attachments, CancellationToken ct) =>
            {
                if (file is null)
                {
                    throw new Infrastructure.Errors.ValidationFailedException("file", "กรุณาเลือกไฟล์");
                }

                var created = await attachments.UploadAsync(assetId, file, ct);
                return Results.Created($"/api/v1/assets/{assetId}/attachments/{created.Id}", created);
            })
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(AttachmentsService.MaxFileBytes + UploadLimits.FormOverheadBytes));

        staff.MapGet("/{attachmentId:guid}", async (Guid assetId, Guid attachmentId, AttachmentsService attachments, HttpResponse response, CancellationToken ct) =>
            Download(await attachments.OpenAsync(assetId, attachmentId, ct), response));

        staff.MapDelete("/{attachmentId:guid}", async (Guid assetId, Guid attachmentId, AttachmentsService attachments, CancellationToken ct) =>
        {
            await attachments.DeleteAsync(assetId, attachmentId, ct);
            return Results.NoContent();
        });

        // By asset code, like the holder's own asset page (whose answer deliberately carries no asset id).
        var mine = api.MapGroup("/me/assets/by-code/{assetCode}/attachments").WithTags("Me");

        mine.MapGet("/", async (string assetCode, AttachmentsService attachments, CancellationToken ct) =>
            Results.Ok(await attachments.ListForHolderAsync(assetCode, ct)));

        mine.MapGet("/{attachmentId:guid}", async (string assetCode, Guid attachmentId, AttachmentsService attachments, HttpResponse response, CancellationToken ct) =>
            Download(await attachments.OpenForHolderAsync(assetCode, attachmentId, ct), response));

        return api;
    }

    internal static IResult Download(AttachmentFile file, HttpResponse response)
    {
        // Never let a browser guess the type, and keep files out of shared caches.
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers.CacheControl = "private, no-store";
        // Images may be shown on the page; a PDF is always saved as a file.
        var inline = file.ContentType.StartsWith("image/", StringComparison.Ordinal);
        return Results.File(file.Content, file.ContentType, inline ? null : file.FileName, enableRangeProcessing: false);
    }
}
