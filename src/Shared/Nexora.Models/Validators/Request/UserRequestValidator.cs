using FluentValidation;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Validators.Shared;

namespace Nexora.Models.Validators.Request;

public sealed class UserRequestValidator : AbstractValidator<UserRequest>
{
    public UserRequestValidator()
    {
        RuleFor(request => request.UserId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.OrganisationId!).SetValidator(new IdentifierValidator()).When(x => x.OrganisationId is not null);
    }
}

public class UpdateRecoveryEmailRequestValidator : AbstractValidator<UpdateRecoveryEmailRequest>
{
    public UpdateRecoveryEmailRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(256).EmailAddress();
    }
}

public class ChangeEmailRequestValidator : AbstractValidator<ChangeEmailRequest>
{
    public ChangeEmailRequestValidator()
    {
        RuleFor(x => x.NewEmail).NotEmpty().MaximumLength(256).EmailAddress();
    }
}

public class ChangeEmailRequestDtoValidator : AbstractValidator<ChangeEmailRequestDto>
{
    public ChangeEmailRequestDtoValidator()
    {
        RuleFor(x => x.NewEmail).NotEmpty().MaximumLength(1400);
        RuleFor(x => x.Token).NotEmpty().MaximumLength(4096);
    }
}

public class VerifyAccountRequestValidator : AbstractValidator<VerifyAccountRequest>
{
    public VerifyAccountRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(1400);
        RuleFor(x => x.EmailConfirmationToken).NotEmpty().MaximumLength(4096);
        RuleFor(x => x.ResetPasswordToken).NotEmpty().MaximumLength(4096);
        RuleFor(x => x.NewPassword).NotEmpty();
    }
}

public class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(1400);
        RuleFor(x => x.ResetPasswordToken).NotEmpty().MaximumLength(4096);
        RuleFor(x => x.NewPassword).NotEmpty();
    }
}

public class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty();
        RuleFor(x => x.NewPassword).NotEmpty();
    }
}

public class SendResetPasswordEmailRequestValidator : AbstractValidator<SendResetPasswordEmailRequest>
{
    public SendResetPasswordEmailRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(256).EmailAddress();
    }
}

public class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(256).EmailAddress();
        RuleFor(x => x.Password).NotEmpty();
    }
}