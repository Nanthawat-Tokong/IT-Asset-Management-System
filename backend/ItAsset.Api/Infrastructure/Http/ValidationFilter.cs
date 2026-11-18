using System.Text.Json;
using FluentValidation;
using FluentValidation.Results;
using ItAsset.Api.Infrastructure.Errors;
using Microsoft.AspNetCore.Mvc;

namespace ItAsset.Api.Infrastructure.Http;

public static class ValidationFilter
{
    /// <summary>Validates the endpoint's <typeparamref name="T"/> argument before the handler runs.</summary>
    public static RouteHandlerBuilder WithValidation<T>(this RouteHandlerBuilder builder) =>
        builder.AddEndpointFilter(async (context, next) =>
        {
            var argument = context.Arguments.OfType<T>().FirstOrDefault();
            if (argument is null)
            {
                return await next(context);
            }

            var validator = context.HttpContext.RequestServices.GetRequiredService<IValidator<T>>();
            var result = await validator.ValidateAsync(argument, context.HttpContext.RequestAborted);
            return result.IsValid ? await next(context) : Problem(result);
        });

    private static IResult Problem(ValidationResult result)
    {
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status400BadRequest,
            Detail = Messages.ValidationFailed,
        };
        problem.Extensions[ProblemDetailsSetup.ErrorsKey] = result.Errors
            .GroupBy(failure => FieldName(failure.PropertyName))
            .ToDictionary(group => group.Key, group => group.Select(failure => failure.ErrorMessage).Distinct().ToArray());

        return Results.Problem(problem);
    }

    // "Lines[0].SerialNumber" -> "lines[0].serialNumber"
    private static string FieldName(string propertyName) =>
        string.Join('.', propertyName.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
}
