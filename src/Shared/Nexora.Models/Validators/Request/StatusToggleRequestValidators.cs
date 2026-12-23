using FluentValidation;
using Nexora.Models.Dtos.Requests;

namespace Nexora.Models.Validators.Request;

public sealed class ToggleStaffStatusRequestValidator : AbstractValidator<ToggleStaffStatusRequest>
{
    public ToggleStaffStatusRequestValidator()
    {
        RuleFor(x => x.StaffId).Must(x => Guid.TryParseExact(x, "D", out _)).WithMessage("Provide a Staff ID in hyphenated GUID format.");
    }
}

public sealed class ToggleOrganisationStatusRequestValidator : AbstractValidator<ToggleOrganisationStatusRequest>
{
    public ToggleOrganisationStatusRequestValidator()
    {
        RuleFor(x => x.OrganisationId).Must(x => Guid.TryParseExact(x, "D", out _)).WithMessage("Provide an organisation ID in hyphenated GUID format.");
    }
}