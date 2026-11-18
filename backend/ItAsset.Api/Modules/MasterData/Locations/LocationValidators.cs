using FluentValidation;

namespace ItAsset.Api.Modules.MasterData.Locations;

public static class LocationRules
{
    public const int MaxPartLength = 100;
}

public sealed class SaveLocationRequestValidator : AbstractValidator<SaveLocationRequest>
{
    public SaveLocationRequestValidator()
    {
        RuleFor(x => x.Code).ValidCode();
        RuleFor(x => x.Name).ValidName();
        RuleFor(x => x.Building).MaximumLength(LocationRules.MaxPartLength);
        RuleFor(x => x.Floor).MaximumLength(LocationRules.MaxPartLength);
        RuleFor(x => x.Room).MaximumLength(LocationRules.MaxPartLength);
    }
}
