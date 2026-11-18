using FluentValidation;

namespace ItAsset.Api.Modules.MasterData.Contracts;

public static class ContractRules
{
    public const int MaxContractNoLength = 100;
    public const int MaxDescriptionLength = 1000;
}

public sealed class SaveContractRequestValidator : AbstractValidator<SaveContractRequest>
{
    public SaveContractRequestValidator()
    {
        RuleFor(x => x.ContractNo).NotEmpty().WithMessage("กรุณาระบุเลขที่สัญญา").MaximumLength(ContractRules.MaxContractNoLength);
        RuleFor(x => x.VendorId).NotEmpty().WithMessage("กรุณาเลือกผู้ขาย");
        RuleFor(x => x.StartDate).NotEmpty().WithMessage("กรุณาระบุวันเริ่ม");
        RuleFor(x => x.EndDate)
            .NotEmpty().WithMessage("กรุณาระบุวันสิ้นสุด")
            .GreaterThanOrEqualTo(x => x.StartDate).WithMessage("วันสิ้นสุดต้องไม่ก่อนวันเริ่ม");
        RuleFor(x => x.Description).MaximumLength(ContractRules.MaxDescriptionLength);
    }
}
