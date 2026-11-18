using FluentValidation;
using ItAsset.Api.Infrastructure.Errors;

namespace ItAsset.Api.Infrastructure.Time;

/// <summary>Dates are stored in the Christian calendar; a Buddhist year typed by mistake falls outside this range.</summary>
public static class DateRules
{
    public const int MinYear = 1950;
    public const int MaxYear = 2200;

    public static bool HasChristianYear(DateOnly date) => date.Year is >= MinYear and <= MaxYear;

    public static IRuleBuilderOptions<T, DateOnly> ChristianYear<T>(this IRuleBuilder<T, DateOnly> rule) =>
        rule.Must(date => HasChristianYear(date)).WithMessage(Messages.ChristianYearRequired);

    public static IRuleBuilderOptions<T, DateOnly?> ChristianYear<T>(this IRuleBuilder<T, DateOnly?> rule) =>
        rule.Must(date => date is not { } value || HasChristianYear(value)).WithMessage(Messages.ChristianYearRequired);
}
