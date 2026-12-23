using ItAsset.Api.Infrastructure.Time;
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

public sealed class SendToVendorRequestValidator : AbstractValidator<SendToVendorRequest>
{
    public SendToVendorRequestValidator() =>
        RuleFor(x => x.VendorTicketNo).NotEmpty().WithMessage("กรุณาระบุเลขใบงาน").MaximumLength(MaintenanceRules.MaxTicketNoLength);
}

public sealed class ResolveRepairRequestValidator : AbstractValidator<ResolveRepairRequest>
{
    public ResolveRepairRequestValidator()
    {
        RuleFor(x => x.Resolution).NotEmpty().WithMessage("กรุณาระบุผลการซ่อม").MaximumLength(MaintenanceRules.MaxTextLength);
        RuleFor(x => x.Cost)
            .GreaterThanOrEqualTo(0).WithMessage("ค่าใช้จ่ายต้องไม่ติดลบ")
            .PrecisionScale(MaintenanceRules.CostPrecision, MaintenanceRules.CostScale, true).WithMessage("ค่าใช้จ่ายไม่ถูกต้อง");
    }
}

public sealed class CancelMaintenanceRequestValidator : AbstractValidator<CancelMaintenanceRequest>
{
    public CancelMaintenanceRequestValidator() => RuleFor(x => x.Note).MaximumLength(MaintenanceRules.MaxTextLength);
}

public sealed class RecordPreventiveRequestValidator : AbstractValidator<RecordPreventiveRequest>
{
    public RecordPreventiveRequestValidator()
    {
        RuleFor(x => x.AssetId).NotEmpty().WithMessage("กรุณาเลือกทรัพย์สิน");
        RuleFor(x => x.PerformedOn).NotEmpty().WithMessage("กรุณาระบุวันที่ดำเนินการ").ChristianYear();
        RuleFor(x => x.Note).MaximumLength(MaintenanceRules.MaxTextLength);
        RuleFor(x => x.Cost)
            .GreaterThanOrEqualTo(0).WithMessage("ค่าใช้จ่ายต้องไม่ติดลบ")
            .PrecisionScale(MaintenanceRules.CostPrecision, MaintenanceRules.CostScale, true).WithMessage("ค่าใช้จ่ายไม่ถูกต้อง");
    }
}
