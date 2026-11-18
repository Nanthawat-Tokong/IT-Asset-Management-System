using System.Text;
using FluentValidation;

namespace ItAsset.Api.Modules.Auth;

public static class PasswordRules
{
    public const int MinimumLength = 8;

    /// <summary>BCrypt ignores everything after 72 bytes; a Thai character takes 3.</summary>
    public const int MaximumBytes = 72;

    public static IRuleBuilderOptions<T, string> ValidNewPassword<T>(this IRuleBuilderInitial<T, string> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("กรุณาระบุรหัสผ่าน")
            .MinimumLength(MinimumLength).WithMessage($"รหัสผ่านต้องมีอย่างน้อย {MinimumLength} ตัวอักษร")
            .Must(password => Encoding.UTF8.GetByteCount(password) <= MaximumBytes).WithMessage("รหัสผ่านยาวเกินไป");
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Username).NotEmpty().WithMessage("กรุณาระบุชื่อผู้ใช้").MaximumLength(100);
        // The upper limit keeps very long inputs away from the password hash.
        RuleFor(x => x.Password).NotEmpty().WithMessage("กรุณาระบุรหัสผ่าน").MaximumLength(200);
    }
}

public sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty().WithMessage("กรุณาระบุรหัสผ่านปัจจุบัน").MaximumLength(200);
        RuleFor(x => x.NewPassword).ValidNewPassword();
    }
}
