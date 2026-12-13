using FluentValidation;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Validators.Shared;

namespace Nexora.Models.Validators.Request;

public sealed class UpdateRoleClaimsRequestValidator : AbstractValidator<UpdateRoleClaimsRequest>
{
    public UpdateRoleClaimsRequestValidator()
    {
        RuleFor(x => x.RoleId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.RoleTypeId).GreaterThan(0);
        RuleFor(x => x.OrganisationId!).SetValidator(new IdentifierValidator()).When(x => x.OrganisationId is not null);
        RuleFor(x => x.Menus).NotNull();
        RuleForEach(x => x.Menus).NotNull().ChildRules(menu =>
        {
            menu.RuleFor(x => x.MenuId).NotEmpty().SetValidator(new IdentifierValidator());
            menu.RuleFor(x => x.Claims).NotNull();
            menu.RuleForEach(x => x.Claims).Cascade(CascadeMode.Stop).NotEmpty().SetValidator(new PermissionCodeValidator());
        });
    }
}