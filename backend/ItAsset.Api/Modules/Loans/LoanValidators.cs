using FluentValidation;

namespace ItAsset.Api.Modules.Loans;

public sealed class CreateLoanRequestValidator : AbstractValidator<CreateLoanRequest>
{
    public CreateLoanRequestValidator()
    {
        RuleFor(x => x.CategoryId).NotEmpty().WithMessage("กรุณาเลือกประเภท");
        RuleFor(x => x.Purpose).NotEmpty().WithMessage("กรุณาระบุวัตถุประสงค์").MaximumLength(LoanRules.MaxPurposeLength);
        RuleFor(x => x.StartDate).NotEmpty().WithMessage("กรุณาระบุวันที่ยืม");
        RuleFor(x => x.DueDate).NotEmpty().WithMessage("กรุณาระบุวันที่คืน")
            .GreaterThanOrEqualTo(x => x.StartDate).WithMessage("วันที่คืนต้องไม่ก่อนวันที่ยืม");
    }
}
