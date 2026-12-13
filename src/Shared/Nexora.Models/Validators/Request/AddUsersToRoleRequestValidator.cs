using FluentValidation;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Validators.Shared;

namespace Nexora.Models.Validators.Request;

public sealed class AddUsersToRoleRequestValidator : AbstractValidator<AddUsersToRoleRequest>
{
    public AddUsersToRoleRequestValidator()
    {
        RuleFor(x => x.RoleId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.UserIds).NotEmpty();
        RuleForEach(x => x.UserIds).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.OrganisationId!).SetValidator(new IdentifierValidator()).When(x => x.OrganisationId is not null);
    }
}