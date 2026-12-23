using ItAsset.Api.Infrastructure.Time;
using FluentValidation;

namespace ItAsset.Api.Modules.Disposals;

public sealed class DisposeAssetRequestValidator : AbstractValidator<DisposeAssetRequest>
{
    public DisposeAssetRequestValidator()
    {
        RuleFor(x => x.Method).NotNull().WithMessage("กรุณาเลือกวิธีจำหน่าย").IsInEnum().WithMessage("วิธีจำหน่ายไม่ถูกต้อง");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("กรุณาระบุเหตุผล").MaximumLength(DisposalRules.MaxTextLength);
        RuleFor(x => x.ApprovalDocNo).NotEmpty().WithMessage("กรุณาระบุเลขหนังสืออนุมัติ").MaximumLength(DisposalRules.MaxDocNoLength);
        RuleFor(x => x.DisposedAt).NotNull().WithMessage("กรุณาระบุวันที่จำหน่าย").ChristianYear();
        RuleFor(x => x.Proceeds)
            .GreaterThanOrEqualTo(0).WithMessage("เงินที่ได้ต้องไม่ติดลบ")
            .PrecisionScale(DisposalRules.MoneyPrecision, DisposalRules.MoneyScale, true).WithMessage("จำนวนเงินไม่ถูกต้อง");
    }
}
