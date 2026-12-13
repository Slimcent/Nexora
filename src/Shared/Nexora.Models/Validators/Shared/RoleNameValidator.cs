using FluentValidation;

namespace Nexora.Models.Validators.Shared;

public sealed class RoleNameValidator : AbstractValidator<string>
{
    public RoleNameValidator()
    {
        RuleFor(name => name).Must(name => name.Trim().Length <= 256 && !name.Any(char.IsControl))
            .WithMessage("Role names must contain at most 256 characters and no control characters.");
    }
}