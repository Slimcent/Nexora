using FluentValidation;
using Nexora.Models.Dtos.Requests;

namespace Nexora.Models.Validators.Request;

public class CreateUpdateMenuRequestValidator : AbstractValidator<CreateUpdateMenuRequest>
{
    public CreateUpdateMenuRequestValidator()
    {
        RuleFor(x => x.Name).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Provide a menu name.")
            .MaximumLength(200).WithMessage("The menu name cannot exceed 200 characters.");
    }
}