using FluentValidation;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Validators.Shared;

namespace Nexora.Models.Validators.Request;

public sealed class ToggleRolesRequestValidator : AbstractValidator<ToggleRolesRequest>
{
    public ToggleRolesRequestValidator()
    {
        RuleFor(x => x.RoleIds).NotEmpty();
        RuleForEach(x => x.RoleIds).NotEmpty().SetValidator(new IdentifierValidator());
    }
}