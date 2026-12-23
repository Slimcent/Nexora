using FluentValidation;
using Nexora.Models.Dtos.Requests;

namespace Nexora.Models.Validators.Request;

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