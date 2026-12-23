using System.Globalization;
using FluentValidation;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Logging;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Seeding;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Audit;
using ItAsset.Api.Modules.Auth;
using ItAsset.Api.Modules.Attachments;
using ItAsset.Api.Modules.Dashboard;
using ItAsset.Api.Modules.Depreciation;
using ItAsset.Api.Modules.Disposals;
using ItAsset.Api.Modules.StockCounts;
using ItAsset.Api.Modules.Health;
using ItAsset.Api.Modules.Loans;
using ItAsset.Api.Modules.Maintenance;
using ItAsset.Api.Modules.MasterData;
using ItAsset.Api.Modules.Me;
using ItAsset.Api.Modules.Movements;
using ItAsset.Api.Modules.Notifications;
using ItAsset.Api.Modules.Settings;
using ItAsset.Api.Modules.Reports;
using ItAsset.Api.Modules.Users;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

// A Thai Windows locale defaults to the Buddhist calendar; never let it reach date parsing or formatting.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
ValidatorOptions.Global.LanguageManager.Culture = new CultureInfo("th");

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApiLogging();
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddApiAuth();
builder.Services.AddApiRateLimiting();
builder.Services.AddPersistence();
builder.Services.ConfigureHttpJsonOptions(options => ApiJson.Configure(options.SerializerOptions));
builder.Services.AddApiProblemDetails();
builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddCors();
builder.Services.AddOptions<CorsOptions>().Configure<IConfiguration>((options, configuration) =>
    options.AddDefaultPolicy(policy => policy
        .WithOrigins(configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials()));
builder.Services.AddOpenApi();

builder.Services.AddAuthModule();
builder.Services.AddUsersModule();
builder.Services.AddAssetsModule();
builder.Services.AddMovementsModule();
builder.Services.AddLoansModule();
builder.Services.AddMaintenanceModule();
builder.Services.AddDepreciationModule();
builder.Services.AddDisposalsModule();
builder.Services.AddStockCountsModule();
builder.Services.AddNotificationsModule();
builder.Services.AddSettingsModule();
builder.Services.AddReportsModule();
builder.Services.AddDashboardModule();
builder.Services.AddAttachmentsModule();
builder.Services.AddScoped<DevSeeder>();

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

if (LicenseKeyCommand.IsRequested(args))
{
    Environment.ExitCode = await LicenseKeyCommand.RunAsync(app.Services, app.Configuration, args, Console.Out, CancellationToken.None);
    return;
}

// Before the bootstrap: the sample data is only added to a system with no users.
if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Seed:DevData"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<DevSeeder>().SeedAsync(CancellationToken.None);
}

await AdminBootstrapper.RunAsync(app.Services);

await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<LegacyAttachmentImporter>().RunAsync();
}

// First, so the request log, the login limit and the audit log all see the real client address.
app.UseTrustedForwardedHeaders();
app.UseApiRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseMiddleware<MustChangePasswordMiddleware>();
app.UseAuthorization();
app.UseEndpointRequestSizeLimits();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "v1"));
}

// Every API route needs a signed-in user unless it opts out with AllowAnonymous.
var api = app.MapGroup("/api/v1").RequireAuthorization();
api.MapHealthEndpoints();
api.MapAuthEndpoints();
api.MapUsersEndpoints();
api.MapMasterDataEndpoints();
api.MapAssetsEndpoints();
api.MapAttachmentsEndpoints();
api.MapMovementsEndpoints();
api.MapLoansEndpoints();
api.MapMaintenanceEndpoints();
api.MapDepreciationEndpoints();
api.MapDisposalEndpoints();
api.MapStockCountsEndpoints();
api.MapNotificationEndpoints();
api.MapSettingsEndpoints();
api.MapReportsEndpoints();
api.MapDashboardEndpoints();
api.MapMeEndpoints();
api.MapAuditEndpoints();

await app.RunAsync();

public partial class Program;
