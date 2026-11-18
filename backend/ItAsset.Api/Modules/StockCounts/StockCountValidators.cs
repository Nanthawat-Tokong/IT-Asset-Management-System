using FluentValidation;
using ItAsset.Api.Infrastructure.Errors;

namespace ItAsset.Api.Modules.StockCounts;

public sealed class OpenStockCountRequestValidator : AbstractValidator<OpenStockCountRequest>
{
    public OpenStockCountRequestValidator() =>
        RuleFor(x => x.Name).NotEmpty().WithMessage(Messages.StockCountNameRequired).MaximumLength(StockCountRules.MaxNameLength);
}

public sealed class ScanRequestValidator : AbstractValidator<ScanRequest>
{
    public ScanRequestValidator()
    {
        RuleFor(x => x.Text).NotEmpty().WithMessage("กรุณาระบุข้อความที่สแกน").MaximumLength(Assets.AssetRules.MaxQrRawLength);
        RuleFor(x => x.LocationId).NotEmpty().WithMessage(Messages.ScanLocationRequired);
    }
}
