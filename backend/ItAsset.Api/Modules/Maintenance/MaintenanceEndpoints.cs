using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Http;

namespace ItAsset.Api.Modules.Maintenance;

public sealed record MaintenanceListQuery(string? Status, bool? Mine);

public static class MaintenanceEndpoints
{
    public static IServiceCollection AddMaintenanceModule(this IServiceCollection services)
    {
        services.AddScoped<MaintenanceService>();
        return services;
    }

    public static RouteGroupBuilder MapMaintenanceEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/maintenance").WithTags("Maintenance");

        // Any signed-in role may report; the service limits a general user to what they hold.
        group.MapPost("/", async (ReportRepairRequest request, MaintenanceService maintenance, CancellationToken ct) =>
            {
                var created = await maintenance.ReportAsync(request, ct);
                var id = created is MyMaintenanceDto mine ? mine.Id : ((MaintenanceDto)created).Id;
                return Results.Created($"/api/v1/maintenance/{id}", created);
            })
            .WithValidation<ReportRepairRequest>();

        var staff = group.MapGroup("").RequireAuthorization(Policies.Staff);
        staff.MapGet("/", async ([AsParameters] MaintenanceListQuery filter, [AsParameters] PageQuery page, MaintenanceService maintenance, CancellationToken ct) =>
            Results.Ok(await maintenance.ListAsync(filter.Status, null, page, ct, filter.Mine ?? false)));

        staff.MapGet("/assignees", async (MaintenanceService maintenance, CancellationToken ct) =>
            Results.Ok(await maintenance.ListAssigneesAsync(ct)));

        staff.MapPost("/{id:guid}/assign", async (Guid id, AssignRepairRequest request, MaintenanceService maintenance, CancellationToken ct) =>
            Results.Ok(await maintenance.AssignAsync(id, request, ct)));

        staff.MapPost("/preventive", async (RecordPreventiveRequest request, MaintenanceService maintenance, CancellationToken ct) =>
            {
                var created = await maintenance.RecordPreventiveAsync(request, ct);
                return Results.Created($"/api/v1/maintenance/{created.Id}", created);
            })
            .WithValidation<RecordPreventiveRequest>();

        staff.MapPost("/{id:guid}/start", async (Guid id, MaintenanceService maintenance, CancellationToken ct) =>
            Results.Ok(await maintenance.StartAsync(id, ct)));

        staff.MapPost("/{id:guid}/send-to-vendor", async (Guid id, SendToVendorRequest request, MaintenanceService maintenance, CancellationToken ct) =>
                Results.Ok(await maintenance.SendToVendorAsync(id, request, ct)))
            .WithValidation<SendToVendorRequest>();

        staff.MapPost("/{id:guid}/resolve", async (Guid id, ResolveRepairRequest request, MaintenanceService maintenance, CancellationToken ct) =>
                Results.Ok(await maintenance.ResolveAsync(id, request, ct)))
            .WithValidation<ResolveRepairRequest>();

        staff.MapPost("/{id:guid}/cancel", async (Guid id, CancelMaintenanceRequest request, MaintenanceService maintenance, CancellationToken ct) =>
                Results.Ok(await maintenance.CancelAsync(id, request, ct)))
            .WithValidation<CancelMaintenanceRequest>();

        api.MapGet("/assets/{id:guid}/maintenance", async (Guid id, [AsParameters] PageQuery page, MaintenanceService maintenance, CancellationToken ct) =>
                Results.Ok(await maintenance.ListAsync(null, id, page, ct)))
            .WithTags("Maintenance")
            .RequireAuthorization(Policies.Staff);

        return api;
    }
}
