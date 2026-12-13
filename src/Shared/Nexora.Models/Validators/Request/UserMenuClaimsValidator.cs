using FluentValidation;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Validators.Shared;

namespace Nexora.Models.Validators.Request;

public sealed class UserMenuClaimsValidator : AbstractValidator<UserMenuClaims>
{
    public UserMenuClaimsValidator()
    {
        RuleFor(x => x.MenuId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.Claims).NotNull()
            .Must(x => x is null || x.Where(claim => claim is not null).Select(claim => claim.Claim?.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() == x.Count)
            .WithMessage("A menu cannot contain duplicate or null permission entries.");
        RuleForEach(x => x.Claims).NotNull().ChildRules(claim =>
        {
            claim.RuleFor(x => x.Claim).NotEmpty().SetValidator(new PermissionCodeValidator());
            claim.RuleFor(x => x.BlackListed).NotNull();
        });
    }
}