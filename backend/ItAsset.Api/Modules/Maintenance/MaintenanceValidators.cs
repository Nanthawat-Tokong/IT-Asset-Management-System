using FluentValidation;

namespace ItAsset.Api.Modules.Maintenance;

public sealed class ReportRepairRequestValidator : AbstractValidator<ReportRepairRequest>
{
    public ReportRepairRequestValidator()
    {
        RuleFor(x => x.AssetId).NotEmpty().WithMessage("กรุณาเลือกทรัพย์สิน");
        RuleFor(x => x.Symptom).NotEmpty().WithMessage("กรุณาระบุอาการ").MaximumLength(MaintenanceRules.MaxTextLength);
    }
}
