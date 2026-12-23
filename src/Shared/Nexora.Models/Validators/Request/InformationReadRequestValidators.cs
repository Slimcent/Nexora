using FluentValidation;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Validators.Shared;

namespace Nexora.Models.Validators.Request;

public sealed class GetStaffRequestValidator : AbstractValidator<GetStaffRequest>
{
    public GetStaffRequestValidator()
    {
        RuleFor(x => x.UserId).NotEmpty().SetValidator(new IdentifierValidator());
    }
}

public sealed class GetOrganisationRequestValidator : AbstractValidator<GetOrganisationRequest>
{
    public GetOrganisationRequestValidator()
    {
        RuleFor(x => x.OrganisationId).NotEmpty().SetValidator(new IdentifierValidator());
    }
}

public sealed class GetUserOrganisationsRequestValidator : AbstractValidator<GetUserOrganisationsRequest>
{
    public GetUserOrganisationsRequestValidator()
    {
        RuleFor(x => x.UserId).NotEmpty().SetValidator(new IdentifierValidator());
    }
}
