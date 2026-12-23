using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Security;
using ItAsset.Api.Modules.Assets.Qr;
using Microsoft.AspNetCore.Mvc;

namespace ItAsset.Api.Modules.Assets;

public static class AssetsEndpoints
{
    public static IServiceCollection AddAssetsModule(this IServiceCollection services)
    {
        services.AddOptions<LicenseKeyOptions>()
            .BindConfiguration(LicenseKeyOptions.Section)
            .Validate(options => options.HasValidKeys, "LicenseKeys needs an ActiveKeyId with a Base64 key of 32 bytes.")
            .ValidateOnStart();
        services.AddSingleton<ILicenseKeyProtector, LicenseKeyProtector>();

        services.AddScoped<StaffGuard>();
        services.AddScoped<AssetCodeGenerator>();
        services.AddScoped<AssetsService>();
        services.AddScoped<LicenseKeyMaintenance>();
        services.AddScoped<QrMatchingService>();
        services.AddScoped<AssetImportService>();
        return services;
    }

    public static RouteGroupBuilder MapAssetsEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/assets").WithTags("Assets").RequireAuthorization(Policies.Staff);

        group.MapGet("/", async (
                [AsParameters] AssetListQuery filter,
                [AsParameters] PageQuery page,
                AssetsService assets,
                CancellationToken ct) =>
            Results.Ok(await assets.ListAsync(filter, page, ct)));

        group.MapGet("/gov-asset-no/next", async (Guid categoryId, DateOnly? purchaseDate, AssetsService assets, CancellationToken ct) =>
            Results.Ok(await assets.ProposeGovAssetNoAsync(categoryId, purchaseDate, ct)));

        group.MapPost("/parse-qr", async (ParseQrRequest request, QrMatchingService matching, CancellationToken ct) =>
                Results.Ok(await matching.MatchAsync(request.Text, ct)))
            .WithValidation<ParseQrRequest>();

        group.MapPost("/", async (CreateAssetRequest request, AssetsService assets, CancellationToken ct) =>
            {
                var created = await assets.CreateAsync(request, ct);
                return Results.Created($"/api/v1/assets/{created.Id}", created);
            })
            .WithValidation<CreateAssetRequest>();

        group.MapGet("/import/template", async (AssetImportService import, CancellationToken ct) =>
            Results.File(await import.BuildTemplateAsync(ct), AssetImportService.XlsxContentType, "asset-import-template.xlsx"));

        // A trial run unless dryRun=false is given explicitly. Bearer tokens, not cookies, authorise this call,
        // so the form needs no antiforgery token.
        group.MapPost("/import", async (IFormFile? file, bool? dryRun, AssetImportService import, CancellationToken ct) =>
            {
                if (file is null || file.Length == 0)
                {
                    throw new ValidationFailedException("file", "กรุณาเลือกไฟล์ Excel");
                }

                if (file.Length > AssetImportService.MaxFileBytes)
                {
                    throw new ValidationFailedException("file", $"ไฟล์ต้องไม่เกิน {AssetImportService.MaxFileBytes / 1024 / 1024} MB");
                }

                await using var stream = file.OpenReadStream();
                return Results.Ok(await import.ImportAsync(stream, dryRun ?? true, ct));
            })
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(AssetImportService.MaxFileBytes + UploadLimits.FormOverheadBytes));

        group.MapGet("/{id:guid}", async (Guid id, AssetsService assets, CancellationToken ct) =>
            Results.Ok(await assets.GetAsync(id, ct)));

        group.MapGet("/by-code/{assetCode}", async (string assetCode, AssetsService assets, CancellationToken ct) =>
            Results.Ok(await assets.GetByCodeAsync(assetCode, ct)));

        group.MapPut("/{id:guid}", async (Guid id, UpdateAssetRequest request, AssetsService assets, CancellationToken ct) =>
                Results.Ok(await assets.UpdateAsync(id, request, ct)))
            .WithValidation<UpdateAssetRequest>();

        group.MapPost("/{id:guid}/license-key/reveal", async (Guid id, AssetsService assets, StaffGuard guard, HttpResponse response, CancellationToken ct) =>
            {
                await guard.RequireAsync(ct);
                var licenseKey = await assets.RevealLicenseKeyAsync(id, ct);
                response.Headers.CacheControl = "no-store";
                return Results.Ok(licenseKey);
            });

        group.MapPut("/{id:guid}/license-key", async (Guid id, UpdateLicenseKeyRequest request, AssetsService assets, CancellationToken ct) =>
                Results.Ok(await assets.UpdateLicenseKeyAsync(id, request, ct)))
            .WithValidation<UpdateLicenseKeyRequest>();

        return api;
    }
}
