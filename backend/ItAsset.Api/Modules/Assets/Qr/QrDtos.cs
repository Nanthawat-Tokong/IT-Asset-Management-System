using FluentValidation;

namespace ItAsset.Api.Modules.Assets.Qr;

public sealed record ParseQrRequest(string Text);

public sealed record ExistingAssetRef(Guid Id, string AssetCode);

/// <summary>The parsed text plus the records it matched. Ids stay null when nothing matched.</summary>
public sealed record ParseQrResponse(
    QrParseResult Parsed,
    Guid? VendorId,
    Guid? ContractId,
    Guid? DepartmentId,
    ExistingAssetRef? ExistingAsset);

public sealed class ParseQrRequestValidator : AbstractValidator<ParseQrRequest>
{
    public ParseQrRequestValidator() =>
        RuleFor(x => x.Text).NotEmpty().WithMessage("กรุณาระบุข้อความจาก QR").MaximumLength(AssetRules.MaxQrRawLength);
}
