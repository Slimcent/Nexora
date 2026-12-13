using FluentValidation;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Validators.Shared;

namespace Nexora.Models.Validators.Request;

public sealed class UserRequestValidator : AbstractValidator<UserRequest>
{
    public UserRequestValidator()
    {
        RuleFor(request => request.UserId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.OrganisationId!).SetValidator(new IdentifierValidator()).When(x => x.OrganisationId is not null);
    }
}