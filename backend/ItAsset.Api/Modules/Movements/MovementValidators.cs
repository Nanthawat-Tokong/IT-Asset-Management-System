using FluentValidation;
using ItAsset.Api.Infrastructure.Errors;

namespace ItAsset.Api.Modules.Movements;

public sealed class AssignAssetRequestValidator : AbstractValidator<AssignAssetRequest>
{
    public AssignAssetRequestValidator()
    {
        RuleFor(x => x.HolderId).NotEmpty().WithMessage(Messages.HolderRequired);
        RuleFor(x => x.Note).MaximumLength(MovementRules.MaxNoteLength);
    }
}

public sealed class UnassignAssetRequestValidator : AbstractValidator<UnassignAssetRequest>
{
    public UnassignAssetRequestValidator() => RuleFor(x => x.Note).MaximumLength(MovementRules.MaxNoteLength);
}
