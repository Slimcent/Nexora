using FluentValidation;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Validators.Shared;

namespace Nexora.Models.Validators.Request;

public sealed class GetUserClaimsRequestValidator : AbstractValidator<GetUserClaimsRequest>
{
    public GetUserClaimsRequestValidator()
    {
        RuleFor(x => x.UserId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.OrganisationId!).SetValidator(new IdentifierValidator()).When(x => x.OrganisationId is not null);
        RuleFor(x => x.RoleTypeId).GreaterThan(0);
    }
}

public sealed class UpdateClaimsRequestValidator : AbstractValidator<UpdateClaimsRequest>
{
    public UpdateClaimsRequestValidator()
    {
        RuleFor(x => x.UserId).NotEmpty().SetValidator(new IdentifierValidator());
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

public sealed class GetPermissionRequestValidator : AbstractValidator<GetPermissionRequest>
{
    public GetPermissionRequestValidator()
    {
        RuleFor(x => x.RoleTypeId).GreaterThan(0);
    }
}

public sealed class GetRolesCursorRequestValidator : AbstractValidator<GetRolesCursorRequest>
{
    public GetRolesCursorRequestValidator()
    {
        RuleFor(x => x.PageSize).InclusiveBetween(AppConstants.Pagination.MinPageSize, AppConstants.Pagination.MaxPageSize);
        RuleFor(x => x.RoleTypeId).GreaterThan(0);
        RuleFor(x => x.OrderBy).Must(x => x is null || x.Trim().ToUpperInvariant() is "NAME" or "CODE")
            .WithMessage("Role sorting supports name and code.");
    }
}
