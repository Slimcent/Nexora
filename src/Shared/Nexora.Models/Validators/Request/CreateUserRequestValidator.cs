using FluentValidation;
using Nexora.Models.Dtos.Requests;

namespace Nexora.Models.Validators.Request;

public class CreateUserRequestValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserRequestValidator()
    {
        RuleFor(x => x.FirstName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.LastName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Email).NotEmpty().MaximumLength(256).EmailAddress();
        RuleFor(x => x.Password).NotEmpty().MaximumLength(256);
        RuleFor(x => x.PhoneNumber).NotEmpty().MaximumLength(32);
        RuleFor(x => x.GenderId).GreaterThan(0);
        RuleFor(x => x.UserTypeId).GreaterThan(0);
        RuleFor(x => x.RoleId).Must(x => Guid.TryParseExact(x, "D", out _)).WithMessage("Provide a role ID in hyphenated GUID format.");
    }
}

public class CreateStaffRequestValidator : AbstractValidator<CreateStaffRequest>
{
    public CreateStaffRequestValidator(IValidator<CreateUserRequest> userValidator)
    {
        Include(userValidator);
    }
}