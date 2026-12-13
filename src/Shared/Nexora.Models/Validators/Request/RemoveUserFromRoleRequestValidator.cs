using FluentValidation;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Validators.Shared;

namespace Nexora.Models.Validators.Request;

public sealed class RemoveUserFromRoleRequestValidator : AbstractValidator<RemoveUserFromRoleRequest>
{
    public RemoveUserFromRoleRequestValidator()
    {
        RuleFor(x => x.UserId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.RoleId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.NewRoleId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.OrganisationId!).SetValidator(new IdentifierValidator()).When(x => x.OrganisationId is not null);
    }
}