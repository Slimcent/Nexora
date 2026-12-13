using FluentValidation;

namespace Nexora.Models.Validators.Shared;

public sealed class PermissionCodeValidator : AbstractValidator<string>
{
    public PermissionCodeValidator()
    {
        RuleFor(code => code).Must(code => code.Trim().Length <= 128 && !code.Any(char.IsControl))
            .WithMessage("Use a permission code of at most 128 characters with no control characters.");
    }
}