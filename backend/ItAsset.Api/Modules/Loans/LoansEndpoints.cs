using ItAsset.Api.Infrastructure.Http;

namespace ItAsset.Api.Modules.Loans;

public static class LoansEndpoints
{
    public static IServiceCollection AddLoansModule(this IServiceCollection services)
    {
        services.AddScoped<LoansService>();
        return services;
    }

    public static RouteGroupBuilder MapLoansEndpoints(this RouteGroupBuilder api)
    {
        // Any signed-in role may request; the service re-checks that the account is still active.
        var group = api.MapGroup("/loan-requests").WithTags("Loans");

        group.MapPost("/", async (CreateLoanRequest request, LoansService loans, CancellationToken ct) =>
            {
                var created = await loans.CreateAsync(request, ct);
                return Results.Created($"/api/v1/loan-requests/{created.Id}", created);
            })
            .WithValidation<CreateLoanRequest>();

        group.MapPost("/{id:guid}/cancel", async (Guid id, LoansService loans, CancellationToken ct) =>
            Results.Ok(await loans.CancelAsync(id, ct)));

        return api;
    }
}
