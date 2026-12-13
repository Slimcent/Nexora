using FluentValidation;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Validators.Shared;

namespace Nexora.Models.Validators.Request;

public sealed class ChangeUserRoleRequestValidator : AbstractValidator<ChangeUserRoleRequest>
{
    public ChangeUserRoleRequestValidator()
    {
        RuleFor(request => request.UserId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(request => request.NewRoleId).NotEmpty().SetValidator(new IdentifierValidator());
    }
}