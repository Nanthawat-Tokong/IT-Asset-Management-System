using ItAsset.Api.Infrastructure.Time;
using FluentValidation;

namespace ItAsset.Api.Modules.Loans;

public sealed class CreateLoanRequestValidator : AbstractValidator<CreateLoanRequest>
{
    public CreateLoanRequestValidator()
    {
        RuleFor(x => x.CategoryId).NotEmpty().WithMessage("กรุณาเลือกประเภท");
        RuleFor(x => x.Purpose).NotEmpty().WithMessage("กรุณาระบุวัตถุประสงค์").MaximumLength(LoanRules.MaxPurposeLength);
        RuleFor(x => x.StartDate).NotEmpty().WithMessage("กรุณาระบุวันที่ยืม").ChristianYear();
        RuleFor(x => x.DueDate).NotEmpty().WithMessage("กรุณาระบุวันที่คืน").ChristianYear()
            .GreaterThanOrEqualTo(x => x.StartDate).WithMessage("วันที่คืนต้องไม่ก่อนวันที่ยืม");
    }
}

public sealed class ApproveLoanRequestValidator : AbstractValidator<ApproveLoanRequest>
{
    public ApproveLoanRequestValidator()
    {
        RuleFor(x => x.AssetId).NotEmpty().WithMessage("กรุณาเลือกทรัพย์สิน");
        RuleFor(x => x.Note).MaximumLength(LoanRules.MaxNoteLength);
    }
}

public sealed class RejectLoanRequestValidator : AbstractValidator<RejectLoanRequest>
{
    public RejectLoanRequestValidator() =>
        RuleFor(x => x.Note).NotEmpty().WithMessage("กรุณาระบุเหตุผล").MaximumLength(LoanRules.MaxNoteLength);
}

public sealed class StartHandoverRequestValidator : AbstractValidator<StartHandoverRequest>
{
    public StartHandoverRequestValidator()
    {
        RuleFor(x => x.ToUserId).NotEmpty().WithMessage("กรุณาเลือกผู้รับ");
        RuleFor(x => x.Note).MaximumLength(LoanRules.MaxNoteLength);
    }
}

public sealed class ReturnLoanRequestValidator : AbstractValidator<ReturnLoanRequest>
{
    public ReturnLoanRequestValidator() => RuleFor(x => x.Note).MaximumLength(LoanRules.MaxNoteLength);
}
