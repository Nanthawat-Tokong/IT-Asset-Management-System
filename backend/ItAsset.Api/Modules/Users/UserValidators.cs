using System.Text.RegularExpressions;
using FluentValidation;
using ItAsset.Api.Modules.Auth;

namespace ItAsset.Api.Modules.Users;

public sealed partial class CreateUserRequestValidator : AbstractValidator<CreateUserRequest>
{
    private const int MinUsernameLength = 3;
    private const int MaxUsernameLength = 50;

    public CreateUserRequestValidator()
    {
        // Usernames are checked in the form they will be stored in (trimmed, lower case).
        RuleFor(x => x.Username)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("กรุณาระบุชื่อผู้ใช้")
            .Must(username => User.NormalizeUsername(username).Length is >= MinUsernameLength and <= MaxUsernameLength)
                .WithMessage($"ชื่อผู้ใช้ต้องมี {MinUsernameLength}-{MaxUsernameLength} ตัวอักษร")
            .Must(username => UsernamePattern().IsMatch(User.NormalizeUsername(username)))
                .WithMessage("ชื่อผู้ใช้ใช้ได้เฉพาะ a-z, 0-9, จุด, ขีดกลาง และขีดล่าง");
        RuleFor(x => x.FullName).NotEmpty().WithMessage("กรุณาระบุชื่อ-นามสกุล").MaximumLength(200);
        RuleFor(x => x.Email)
            .MaximumLength(200)
            .EmailAddress().WithMessage("รูปแบบอีเมลไม่ถูกต้อง")
            .When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Role).IsInEnum();
        RuleFor(x => x.InitialPassword).ValidNewPassword();
    }

    [GeneratedRegex("^[a-z0-9._-]+$")]
    private static partial Regex UsernamePattern();
}

public sealed class UpdateUserRequestValidator : AbstractValidator<UpdateUserRequest>
{
    public UpdateUserRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().WithMessage("กรุณาระบุชื่อ-นามสกุล").MaximumLength(200);
        RuleFor(x => x.Email)
            .MaximumLength(200)
            .EmailAddress().WithMessage("รูปแบบอีเมลไม่ถูกต้อง")
            .When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Role).IsInEnum();
    }
}

public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator() => RuleFor(x => x.NewPassword).ValidNewPassword();
}
