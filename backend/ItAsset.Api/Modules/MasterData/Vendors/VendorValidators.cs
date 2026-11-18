using FluentValidation;

namespace ItAsset.Api.Modules.MasterData.Vendors;

public static class VendorRules
{
    public const int MaxCodeLength = 50;
    public const int MaxPhoneLength = 100;
    public const int MaxEmailLength = 200;
    public const int MaxNoteLength = 1000;
}

public sealed class SaveVendorRequestValidator : AbstractValidator<SaveVendorRequest>
{
    public SaveVendorRequestValidator()
    {
        RuleFor(x => x.Name).ValidName();
        RuleFor(x => x.VendorCode).MaximumLength(VendorRules.MaxCodeLength);
        RuleFor(x => x.ServiceDeskPhone).MaximumLength(VendorRules.MaxPhoneLength);
        RuleFor(x => x.Email)
            .MaximumLength(VendorRules.MaxEmailLength)
            .EmailAddress().WithMessage("รูปแบบอีเมลไม่ถูกต้อง")
            .When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.ContactNote).MaximumLength(VendorRules.MaxNoteLength);
    }
}
