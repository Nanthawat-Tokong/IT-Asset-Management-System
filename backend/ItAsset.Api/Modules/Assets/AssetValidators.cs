using FluentValidation;
using ItAsset.Api.Infrastructure.Time;

namespace ItAsset.Api.Modules.Assets;

public static class AssetRules
{
    public const int MaxAssetCodeLength = 20;
    public const int MaxGovAssetNoLength = 50;
    public const int MaxBrandLength = 100;
    public const int MaxModelLength = 100;
    public const int MaxSpecLength = 2000;
    public const int MaxSerialLength = 100;
    public const int MaxLicenseKeyLength = 500;
    public const int MaxQrRawLength = 4000;
    public const int MaxNotesLength = 2000;
    public const int PricePrecision = 14;
    public const int PriceScale = 2;
}

public sealed class AssetFieldsValidator : AbstractValidator<IAssetFields>
{
    public AssetFieldsValidator()
    {
        RuleFor(x => x.CategoryId).NotEmpty().WithMessage("กรุณาเลือกประเภท");
        RuleFor(x => x.Brand).NotEmpty().WithMessage("กรุณาระบุยี่ห้อ").MaximumLength(AssetRules.MaxBrandLength);
        RuleFor(x => x.Model).NotEmpty().WithMessage("กรุณาระบุรุ่น").MaximumLength(AssetRules.MaxModelLength);
        RuleFor(x => x.Spec).MaximumLength(AssetRules.MaxSpecLength);
        RuleFor(x => x.SerialNumber).MaximumLength(AssetRules.MaxSerialLength);
        RuleFor(x => x.GovAssetNo).MaximumLength(AssetRules.MaxGovAssetNoLength);
        RuleFor(x => x.QrRaw).MaximumLength(AssetRules.MaxQrRawLength);
        RuleFor(x => x.Notes).MaximumLength(AssetRules.MaxNotesLength);
        RuleFor(x => x.PurchasePrice)
            .GreaterThanOrEqualTo(0).WithMessage("ราคาต้องไม่ติดลบ")
            .PrecisionScale(AssetRules.PricePrecision, AssetRules.PriceScale, true).WithMessage("ราคาไม่ถูกต้อง");
        RuleFor(x => x.PurchaseDate).ChristianYear();
        RuleFor(x => x.WarrantyStart).ChristianYear();
        RuleFor(x => x.WarrantyEnd).ChristianYear();
        RuleFor(x => x.LicenseExpiry).ChristianYear();
        RuleFor(x => x.NextMaintenanceDate).ChristianYear();
        RuleFor(x => x.WarrantyEnd)
            .GreaterThanOrEqualTo(x => x.WarrantyStart).WithMessage("วันสิ้นสุดประกันต้องไม่ก่อนวันเริ่มประกัน")
            .When(x => x.WarrantyStart is not null && x.WarrantyEnd is not null);
    }
}

public sealed class CreateAssetRequestValidator : AbstractValidator<CreateAssetRequest>
{
    public CreateAssetRequestValidator()
    {
        Include(new AssetFieldsValidator());
        RuleFor(x => x.LicenseKey).MaximumLength(AssetRules.MaxLicenseKeyLength);
        RuleFor(x => x.LocationId).NotEmpty().WithMessage("กรุณาเลือกสถานที่");
        RuleFor(x => x.Status)
            .Must(status => status is AssetStatus.InUse or AssetStatus.Spare)
            .WithMessage("สถานะเริ่มต้นต้องเป็น ใช้งาน หรือ สำรอง");
        RuleFor(x => x.HolderUserId)
            .Null().WithMessage("ทรัพย์สินสำรองต้องไม่มีผู้ถือ")
            .When(x => x.Status == AssetStatus.Spare);
    }
}

public sealed class UpdateAssetRequestValidator : AbstractValidator<UpdateAssetRequest>
{
    public UpdateAssetRequestValidator() => Include(new AssetFieldsValidator());
}

public sealed class UpdateLicenseKeyRequestValidator : AbstractValidator<UpdateLicenseKeyRequest>
{
    public UpdateLicenseKeyRequestValidator() =>
        RuleFor(x => x.LicenseKey)
            .Must(key => key is null || !string.IsNullOrWhiteSpace(key)).WithMessage("กรุณาระบุ License Key")
            .MaximumLength(AssetRules.MaxLicenseKeyLength);
}
