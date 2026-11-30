using FluentValidation;
using ItAsset.Api.Infrastructure.Errors;

namespace ItAsset.Api.Modules.Movements;

internal static class BulkRules
{
    /// <summary>Asset ids: at least one, and at most MaxBulkAssets once duplicates are removed.</summary>
    public static void AssetIds<T>(this AbstractValidator<T> validator, Func<T, IReadOnlyList<Guid>?> ids)
    {
        validator.RuleFor(x => ids(x)).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(Messages.BulkEmpty)
            .Must(list => list!.Distinct().Count() <= MovementRules.MaxBulkAssets).WithMessage(Messages.BulkTooMany)
            .OverridePropertyName("assetIds");
    }
}

public sealed class BulkTransferRequestValidator : AbstractValidator<BulkTransferRequest>
{
    public BulkTransferRequestValidator()
    {
        this.AssetIds(x => x.AssetIds);
        RuleFor(x => x.ToLocationId)
            .Must((request, _) => request.ToLocationId is not null || request.ToDepartmentId is not null)
            .WithMessage(Messages.BulkTransferTargetRequired);
        RuleFor(x => x.Note).MaximumLength(MovementRules.MaxNoteLength);
    }
}

public sealed class BulkAssignRequestValidator : AbstractValidator<BulkAssignRequest>
{
    public BulkAssignRequestValidator()
    {
        this.AssetIds(x => x.AssetIds);
        RuleFor(x => x.HolderId).NotEmpty().WithMessage(Messages.HolderRequired);
        RuleFor(x => x.Note).MaximumLength(MovementRules.MaxNoteLength);
    }
}

public sealed class BulkUnassignRequestValidator : AbstractValidator<BulkUnassignRequest>
{
    public BulkUnassignRequestValidator()
    {
        this.AssetIds(x => x.AssetIds);
        RuleFor(x => x.Note).MaximumLength(MovementRules.MaxNoteLength);
    }
}
