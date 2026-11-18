using FluentValidation;

namespace ItAsset.Api.Modules.Auth;

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Username).NotEmpty().WithMessage("กรุณาระบุชื่อผู้ใช้").MaximumLength(100);
        // The upper limit keeps very long inputs away from the password hash.
        RuleFor(x => x.Password).NotEmpty().WithMessage("กรุณาระบุรหัสผ่าน").MaximumLength(200);
    }
}
