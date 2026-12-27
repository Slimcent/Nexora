using System.Globalization;
using FluentValidation;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Validators.Shared;

namespace Nexora.Models.Validators.Request;

public sealed class InvitationIdRequestValidator : AbstractValidator<InvitationIdRequest>
{
    public InvitationIdRequestValidator()
    {
        RuleFor(x => x.InvitationId).NotEmpty().SetValidator(new IdentifierValidator());
    }
}

public sealed class GetInvitationRequestValidator : AbstractValidator<GetInvitationRequest>
{
    public GetInvitationRequestValidator()
    {
        RuleFor(x => x.InvitationId).NotEmpty().SetValidator(new IdentifierValidator());
    }
}

public sealed class InvitationTokenRequestValidator : AbstractValidator<InvitationTokenRequest>
{
    public InvitationTokenRequestValidator()
    {
        RuleFor(x => x.InvitationId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.Token).NotEmpty().MaximumLength(4096);
    }
}

public sealed class AcceptInvitationRequestValidator : AbstractValidator<AcceptInvitationRequest>
{
    public AcceptInvitationRequestValidator()
    {
        RuleFor(x => x.InvitationId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.Token).NotEmpty().MaximumLength(4096);
        RuleFor(x => x.FirstName).Must(x => x is null || x.Trim().Length <= 100).WithMessage("Use at most 100 characters.");
        RuleFor(x => x.LastName).Must(x => x is null || x.Trim().Length <= 100).WithMessage("Use at most 100 characters.");
        RuleFor(x => x.Password).MaximumLength(4096);
        RuleFor(x => x.ConfirmPassword).MaximumLength(4096);
    }
}

public sealed class InvitationRequestValidator : AbstractValidator<InvitationRequest>
{
    public InvitationRequestValidator()
    {
        RuleFor(x => x.RoleId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.Email).NotEmpty().MaximumLength(256).EmailAddress();
    }
}

public sealed class CreateInvitationRequestValidator : AbstractValidator<CreateInvitationRequest>
{
    public CreateInvitationRequestValidator()
    {
        RuleFor(x => x.OrganisationId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.RoleId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.Email).NotEmpty().MaximumLength(256).EmailAddress();
    }
}

public sealed class CreateInvitationsRequestValidator : AbstractValidator<CreateInvitationsRequest>
{
    public CreateInvitationsRequestValidator()
    {
        RuleFor(x => x.OrganisationId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.Invitations).NotEmpty();
        RuleForEach(x => x.Invitations).NotNull().SetValidator(new InvitationRequestValidator());
    }
}

public sealed class GetInvitationsRequestValidator : AbstractValidator<GetInvitationsRequest>
{
    public GetInvitationsRequestValidator()
    {
        RuleFor(x => x.OrganisationId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.RoleId!).NotEmpty().SetValidator(new IdentifierValidator()).When(x => x.RoleId is not null);
        RuleFor(x => x.InvitationStatusId).GreaterThan(0).When(x => x.InvitationStatusId.HasValue);
        RuleFor(x => x.PageNumber).Must((x, _) => x.RequestedPageNumber >= AppConstants.Pagination.FirstPage && ((long)x.PageNumber - AppConstants.Pagination.FirstPage) * x.PageSize <= int.MaxValue)
            .WithMessage("The requested page is out of range.");
        RuleFor(x => x.PageSize).Must((x, _) => x.RequestedPageSize is >= AppConstants.Pagination.MinPageSize and <= AppConstants.Pagination.MaxPageSize)
            .WithMessage("The requested page size is out of range.");
        RuleFor(x => x.SearchTerm).MaximumLength(256);
        RuleFor(x => x.StartDate).Must(InvitationDateValidation.IsValid).WithMessage("Start date must be in dd-MM-yyyy format.");
        RuleFor(x => x.EndDate).Must(InvitationDateValidation.IsValid).WithMessage("End date must be in dd-MM-yyyy format.")
            .Must(InvitationDateValidation.CanIncludeEndDate).WithMessage("End date must be before 31-12-9999.");
        RuleFor(x => x.EndDate).Must((x, endDate) => InvitationDateValidation.IsOrdered(x.StartDate, endDate))
            .WithMessage("Start date cannot be greater than end date.");
    }
}

public sealed class GetUserInvitationsRequestValidator : AbstractValidator<GetUserInvitationsRequest>
{
    public GetUserInvitationsRequestValidator()
    {
        RuleFor(x => x.UserId!).NotEmpty().SetValidator(new IdentifierValidator()).When(x => x.UserId is not null);
        RuleFor(x => x.OrganisationId!).NotEmpty().SetValidator(new IdentifierValidator()).When(x => x.OrganisationId is not null);
        RuleFor(x => x.InvitationStatusId).GreaterThan(0).When(x => x.InvitationStatusId.HasValue);
        RuleFor(x => x.PageNumber).Must((x, _) => x.RequestedPageNumber >= AppConstants.Pagination.FirstPage && ((long)x.PageNumber - AppConstants.Pagination.FirstPage) * x.PageSize <= int.MaxValue)
            .WithMessage("The requested page is out of range.");
        RuleFor(x => x.PageSize).Must((x, _) => x.RequestedPageSize is >= AppConstants.Pagination.MinPageSize and <= AppConstants.Pagination.MaxPageSize)
            .WithMessage("The requested page size is out of range.");
        RuleFor(x => x.SearchTerm).MaximumLength(256);
        RuleFor(x => x.StartDate).Must(InvitationDateValidation.IsValid).WithMessage("Start date must be in dd-MM-yyyy format.");
        RuleFor(x => x.EndDate).Must(InvitationDateValidation.IsValid).WithMessage("End date must be in dd-MM-yyyy format.")
            .Must(InvitationDateValidation.CanIncludeEndDate).WithMessage("End date must be before 31-12-9999.");
        RuleFor(x => x.EndDate).Must((x, endDate) => InvitationDateValidation.IsOrdered(x.StartDate, endDate))
            .WithMessage("Start date cannot be greater than end date.");
    }
}

public sealed class GetInvitationStatisticsRequestValidator : AbstractValidator<GetInvitationStatisticsRequest>
{
    public GetInvitationStatisticsRequestValidator()
    {
        RuleFor(x => x.OrganisationId).NotEmpty().SetValidator(new IdentifierValidator());
        RuleFor(x => x.RoleId!).NotEmpty().SetValidator(new IdentifierValidator()).When(x => x.RoleId is not null);
        RuleFor(x => x.StartDate).Must(InvitationDateValidation.IsValid).WithMessage("Start date must be in dd-MM-yyyy format.");
        RuleFor(x => x.EndDate).Must(InvitationDateValidation.IsValid).WithMessage("End date must be in dd-MM-yyyy format.")
            .Must(InvitationDateValidation.CanIncludeEndDate).WithMessage("End date must be before 31-12-9999.");
        RuleFor(x => x.EndDate).Must((x, endDate) => InvitationDateValidation.IsOrdered(x.StartDate, endDate))
            .WithMessage("Start date cannot be greater than end date.");
    }
}

public sealed class GetOrganisationInvitationsRequestValidator : AbstractValidator<GetOrganisationInvitationsRequest>
{
    public GetOrganisationInvitationsRequestValidator()
    {
        RuleFor(x => x.OrganisationId!).NotEmpty().SetValidator(new IdentifierValidator()).When(x => x.OrganisationId is not null);
        RuleFor(x => x.RoleId!).NotEmpty().SetValidator(new IdentifierValidator()).When(x => x.RoleId is not null);
        RuleFor(x => x.InvitationStatusId).GreaterThan(0).When(x => x.InvitationStatusId.HasValue);
        RuleFor(x => x.PageNumber).Must((x, _) => x.RequestedPageNumber >= AppConstants.Pagination.FirstPage && ((long)x.PageNumber - AppConstants.Pagination.FirstPage) * x.PageSize <= int.MaxValue)
            .WithMessage("The requested page is out of range.");
        RuleFor(x => x.PageSize).Must((x, _) => x.RequestedPageSize is >= AppConstants.Pagination.MinPageSize and <= AppConstants.Pagination.MaxPageSize)
            .WithMessage("The requested page size is out of range.");
        RuleFor(x => x.SearchTerm).MaximumLength(256);
        RuleFor(x => x.StartDate).Must(InvitationDateValidation.IsValid).WithMessage("Start date must be in dd-MM-yyyy format.");
        RuleFor(x => x.EndDate).Must(InvitationDateValidation.IsValid).WithMessage("End date must be in dd-MM-yyyy format.")
            .Must(InvitationDateValidation.CanIncludeEndDate).WithMessage("End date must be before 31-12-9999.");
        RuleFor(x => x.EndDate).Must((x, endDate) => InvitationDateValidation.IsOrdered(x.StartDate, endDate))
            .WithMessage("Start date cannot be greater than end date.");
    }
}

internal static class InvitationDateValidation
{
    internal static bool IsValid(string? date) => date is null || TryParse(date, out _);

    internal static bool CanIncludeEndDate(string? date) => !TryParse(date, out DateOnly parsedDate) || parsedDate < DateOnly.MaxValue;

    internal static bool IsOrdered(string? startDate, string? endDate) =>
        !TryParse(startDate, out DateOnly start) || !TryParse(endDate, out DateOnly end) || start <= end;

    private static bool TryParse(string? date, out DateOnly parsedDate) =>
        DateOnly.TryParseExact(date, "dd-MM-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsedDate);
}