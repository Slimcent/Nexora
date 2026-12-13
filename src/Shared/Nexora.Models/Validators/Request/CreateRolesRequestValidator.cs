using FluentValidation;
using Nexora.Models.Dtos.Requests;

namespace Nexora.Models.Validators.Request;

public sealed class CreateRolesRequestValidator : AbstractValidator<CreateRolesRequest>
{
    public CreateRolesRequestValidator()
    {
        RuleFor(x => x.Roles).NotEmpty();

        RuleForEach(x => x.Roles).Cascade(CascadeMode.Stop).NotNull().SetValidator(new CreateRoleRequestValidator());
    }
}