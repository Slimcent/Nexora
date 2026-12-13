using FluentValidation;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Validators.Shared;

namespace Nexora.Models.Validators.Request;

public sealed class CreateRoleRequestValidator : AbstractValidator<CreateRoleRequest>
{
    public CreateRoleRequestValidator()
    {
        RuleFor(request => request.Name).NotEmpty().SetValidator(new RoleNameValidator());
        RuleFor(request => request.Code).NotEmpty().SetValidator(new RoleCodeValidator());
        RuleFor(request => request.RoleTypeId).GreaterThan(0);
        RuleFor(request => request.Description).Must(description => description is null || description.Trim().Length <= 500)
            .WithMessage("Descriptions must contain at most 500 characters.");
    }
}