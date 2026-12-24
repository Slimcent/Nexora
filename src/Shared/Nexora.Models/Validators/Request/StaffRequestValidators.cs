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

public sealed class UpdateStaffRequestValidator : AbstractValidator<UpdateStaffRequest>
{
    public UpdateStaffRequestValidator()
    {
        RuleFor(x => x.StaffId).Must(x => Guid.TryParseExact(x, "D", out _)).WithMessage("Provide a Staff ID in hyphenated GUID format.");
        RuleFor(x => x.FirstName).NotEmpty().MaximumLength(100).When(x => x.FirstName is not null);
        RuleFor(x => x.LastName).NotEmpty().MaximumLength(100).When(x => x.LastName is not null);
        RuleFor(x => x.GenderId).GreaterThan(0);
        RuleFor(x => x.JobTitle).MaximumLength(120);
        When(x => x.Address is not null, () =>
        {
            RuleFor(x => x.Address).Must(x => x is { HasFields: true }).WithMessage("Provide at least one address field.");
            RuleFor(x => x.Address!.Street).MaximumLength(150);
            RuleFor(x => x.Address!.HouseNumber).MaximumLength(20);
            RuleFor(x => x.Address!.AddressLine2).MaximumLength(150);
            RuleFor(x => x.Address!.City).MaximumLength(100);
            RuleFor(x => x.Address!.State).MaximumLength(100);
            RuleFor(x => x.Address!.PostalCode).MaximumLength(20);
            RuleFor(x => x.Address!.Country).MaximumLength(100);
        });
    }
}

public sealed class ToggleStaffStatusRequestValidator : AbstractValidator<ToggleStaffStatusRequest>
{
    public ToggleStaffStatusRequestValidator()
    {
        RuleFor(x => x.StaffId).Must(x => Guid.TryParseExact(x, "D", out _)).WithMessage("Provide a Staff ID in hyphenated GUID format.");
    }
}