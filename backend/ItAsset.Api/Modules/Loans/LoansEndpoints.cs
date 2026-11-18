using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Http;

namespace ItAsset.Api.Modules.Loans;

public sealed record LoanListQuery(string? Status);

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

        var staff = group.MapGroup("").RequireAuthorization(Policies.Staff);

        staff.MapGet("/", async ([AsParameters] LoanListQuery filter, [AsParameters] PageQuery page, LoansService loans, CancellationToken ct) =>
            Results.Ok(await loans.ListAsync(filter.Status, page, ct)));

        staff.MapPost("/{id:guid}/approve", async (Guid id, ApproveLoanRequest request, LoansService loans, CancellationToken ct) =>
                Results.Ok(await loans.ApproveAsync(id, request, ct)))
            .WithValidation<ApproveLoanRequest>();

        staff.MapPost("/{id:guid}/reject", async (Guid id, RejectLoanRequest request, LoansService loans, CancellationToken ct) =>
                Results.Ok(await loans.RejectAsync(id, request, ct)))
            .WithValidation<RejectLoanRequest>();

        staff.MapPost("/{id:guid}/return", async (Guid id, ReturnLoanRequest request, LoansService loans, CancellationToken ct) =>
                Results.Ok(await loans.ReturnAsync(id, request, ct)))
            .WithValidation<ReturnLoanRequest>();

        return api;
    }
}
