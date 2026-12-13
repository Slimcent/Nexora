using FluentValidation;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Validators.Shared;

namespace Nexora.Models.Validators.Request;

public sealed class UpdateUserClaimsRequestValidator : AbstractValidator<UpdateUserClaimsRequest>
{
    public UpdateUserClaimsRequestValidator()
    {
        RuleFor(x => x.UserId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.Menus).NotEmpty()
            .Must(x => x is null || x.Where(menu => menu is not null).Select(menu => menu.MenuId)
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() == x.Count)
            .WithMessage("Each menu must appear only once.");
        RuleForEach(x => x.Menus).NotNull().SetValidator(new UserMenuClaimsValidator());
    }
}