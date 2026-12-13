using FluentValidation;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Validators.Shared;

namespace Nexora.Models.Validators.Request;

public sealed class MenuClaimsValidator : AbstractValidator<MenuClaims>
{
    public MenuClaimsValidator()
    {
        RuleFor(x => x.MenuId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.Claims).NotNull()
            .Must(x => x is null || x.Where(code => code is not null).Select(code => code.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() == x.Count)
            .WithMessage("A menu cannot contain duplicate or null permission codes.");
        RuleForEach(x => x.Claims).NotEmpty().SetValidator(new PermissionCodeValidator());
    }
}