using FluentValidation;
using Nexora.Models.Constants;

namespace Nexora.Models.Validators.Shared;

public sealed class RoleCodeValidator : AbstractValidator<string>
{
    public RoleCodeValidator()
    {
        RuleFor(code => code).Must(code => code.Trim().Length <= SeedingConstants.MaxCodeLength
                && code.Trim().All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
            .WithMessage($"Use up to {SeedingConstants.MaxCodeLength} letters, digits or underscores.");
    }
}