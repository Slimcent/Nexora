using FluentValidation;

namespace Nexora.Models.Validators.Shared;

public sealed class IdentifierValidator : AbstractValidator<string>
{
    public IdentifierValidator()
    {
        RuleFor(id => id).Must(id => id is { Length: 36 } && Guid.TryParseExact(id, "D", out _))
            .WithMessage("Provide a GUID in hyphenated format.");
    }
}