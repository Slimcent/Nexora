using System.Globalization;
using Nexora.Models.Constants;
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

public sealed class GetStaffsRequestValidator : AbstractValidator<GetStaffsRequest>
{
    public GetStaffsRequestValidator()
    {
        RuleFor(x => x.PageNumber).Must((x, _) => x.RequestedPageNumber >= AppConstants.Pagination.FirstPage && ((long)x.PageNumber - AppConstants.Pagination.FirstPage) * x.PageSize <= int.MaxValue)
            .WithMessage("The requested page is out of range.");
        RuleFor(x => x.PageSize).Must((x, _) => x.RequestedPageSize is >= AppConstants.Pagination.MinPageSize and <= AppConstants.Pagination.MaxPageSize)
            .WithMessage("The requested page size is out of range.");
        RuleFor(x => x.SearchTerm).Must(x => x is null || (x.Length <= 256 && !x.Any(char.IsControl)))
            .WithMessage("Use a search term of at most 256 characters with no control characters.");
        RuleFor(x => x.RoleId!).NotEmpty().SetValidator(new IdentifierValidator()).When(x => x.RoleId is not null);
        RuleFor(x => x.GenderId).GreaterThan(0).When(x => x.GenderId.HasValue);
        RuleFor(x => x.StartDate).Must(x => x is null || DateOnly.TryParseExact(x, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            .WithMessage("Use yyyy-MM-dd for the start date.");
        RuleFor(x => x.EndDate).Must(x => x is null || DateOnly.TryParseExact(x, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            .WithMessage("Use yyyy-MM-dd for the end date.");
        RuleFor(x => x.EndDate).Must((x, end) => string.CompareOrdinal(end, x.StartDate) >= 0)
            .When(x => DateOnly.TryParseExact(x.StartDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                && DateOnly.TryParseExact(x.EndDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            .WithMessage("The end date must be on or after the start date.");
    }
}

public sealed class CreateStaffsRequestValidator : AbstractValidator<List<CreateStaffRequest>>
{
    public CreateStaffsRequestValidator(IValidator<CreateStaffRequest> staffValidator)
    {
        RuleFor(x => x).NotEmpty();
        RuleForEach(x => x).NotNull().SetValidator(staffValidator);
    }
}