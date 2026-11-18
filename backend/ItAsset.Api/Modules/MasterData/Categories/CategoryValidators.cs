using FluentValidation;

namespace ItAsset.Api.Modules.MasterData.Categories;

public static class CategoryRules
{
    public const int MaxGovPrefixLength = 20;
}

public sealed class SaveCategoryRequestValidator : AbstractValidator<SaveCategoryRequest>
{
    public SaveCategoryRequestValidator()
    {
        RuleFor(x => x.Code).ValidCode();
        RuleFor(x => x.Name).ValidName();
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.UsefulLifeYears).InclusiveBetween(1, 50).WithMessage("อายุการใช้งานต้องอยู่ระหว่าง 1-50 ปี");
        RuleFor(x => x.MaintenanceIntervalMonths)
            .InclusiveBetween(1, 120).WithMessage("รอบบำรุงรักษาต้องอยู่ระหว่าง 1-120 เดือน")
            .When(x => x.MaintenanceIntervalMonths is not null);
        RuleFor(x => x.GovCodePrefix)
            .MaximumLength(CategoryRules.MaxGovPrefixLength)
            .Matches("^[0-9]+(-[0-9]+)*$").WithMessage("รหัสครุภัณฑ์ต้องเป็นตัวเลขคั่นด้วยขีด เช่น 7440-001")
            .When(x => !string.IsNullOrWhiteSpace(x.GovCodePrefix));
    }
}
