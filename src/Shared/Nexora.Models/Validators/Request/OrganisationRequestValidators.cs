using System.Globalization;
using FluentValidation;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Validators.Shared;

namespace Nexora.Models.Validators.Request;

public sealed class GetOrganisationsRequestValidator : AbstractValidator<GetOrganisationsRequest>
{
    public GetOrganisationsRequestValidator()
    {
        RuleFor(x => x.PageNumber).Must((x, _) => x.RequestedPageNumber >= AppConstants.Pagination.FirstPage && ((long)x.PageNumber - AppConstants.Pagination.FirstPage) * x.PageSize <= int.MaxValue)
            .WithMessage("The requested page is out of range.");
        RuleFor(x => x.PageSize).Must((x, _) => x.RequestedPageSize is >= AppConstants.Pagination.MinPageSize and <= AppConstants.Pagination.MaxPageSize)
            .WithMessage("The requested page size is out of range.");
        RuleFor(x => x.SearchTerm).Must(x => x is null || (x.Length <= 256 && !x.Any(char.IsControl)))
            .WithMessage("Use a search term of at most 256 characters with no control characters.");
        RuleFor(x => x.PlanId!).NotEmpty().SetValidator(new IdentifierValidator()).When(x => x.PlanId is not null);
        RuleFor(x => x.SubscriptionStatusId).GreaterThan(0).When(x => x.SubscriptionStatusId.HasValue);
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

public sealed class GetOrganisationMembersRequestValidator : AbstractValidator<GetOrganisationMembersRequest>
{
    public GetOrganisationMembersRequestValidator()
    {
        RuleFor(x => x.PageNumber).Must((x, _) => x.RequestedPageNumber >= AppConstants.Pagination.FirstPage && ((long)x.PageNumber - AppConstants.Pagination.FirstPage) * x.PageSize <= int.MaxValue)
            .WithMessage("The requested page is out of range.");
        RuleFor(x => x.PageSize).Must((x, _) => x.RequestedPageSize is >= AppConstants.Pagination.MinPageSize and <= AppConstants.Pagination.MaxPageSize)
            .WithMessage("The requested page size is out of range.");
        RuleFor(x => x.SearchTerm).Must(x => x is null || (x.Length <= 256 && !x.Any(char.IsControl)))
            .WithMessage("Use a search term of at most 256 characters with no control characters.");
        RuleFor(x => x.OrganisationId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.RoleId!).NotEmpty().SetValidator(new IdentifierValidator()).When(x => x.RoleId is not null);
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

public sealed class GetOrganisationMemberRequestValidator : AbstractValidator<GetOrganisationMemberRequest>
{
    public GetOrganisationMemberRequestValidator()
    {
        RuleFor(x => x.OrganisationId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.MembershipId).NotEmpty().SetValidator(new IdentifierValidator());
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

public sealed class UpdateOrganisationRequestValidator : AbstractValidator<UpdateOrganisationRequest>
{
    public UpdateOrganisationRequestValidator()
    {
        RuleFor(x => x.OrganisationId).NotEmpty().Must(x => Guid.TryParseExact(x, "D", out _)).WithMessage("Provide an organisation ID in hyphenated GUID format.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Description).MaximumLength(1000);
    }
}

public sealed class ToggleOrganisationStatusRequestValidator : AbstractValidator<ToggleOrganisationStatusRequest>
{
    public ToggleOrganisationStatusRequestValidator()
    {
        RuleFor(x => x.OrganisationId).Must(x => Guid.TryParseExact(x, "D", out _)).WithMessage("Provide an organisation ID in hyphenated GUID format.");
    }
}