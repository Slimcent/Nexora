using System.Globalization;
using Nexora.Models.Constants;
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

public class UpdateRecoveryEmailRequestValidator : AbstractValidator<UpdateRecoveryEmailRequest>
{
    public UpdateRecoveryEmailRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(256).EmailAddress();
    }
}

public class ChangeEmailRequestValidator : AbstractValidator<ChangeEmailRequest>
{
    public ChangeEmailRequestValidator()
    {
        RuleFor(x => x.NewEmail).NotEmpty().MaximumLength(256).EmailAddress();
    }
}

public class ChangeEmailRequestDtoValidator : AbstractValidator<ChangeEmailRequestDto>
{
    public ChangeEmailRequestDtoValidator()
    {
        RuleFor(x => x.NewEmail).NotEmpty().MaximumLength(1400);
        RuleFor(x => x.Token).NotEmpty().MaximumLength(4096);
    }
}

public class VerifyAccountRequestValidator : AbstractValidator<VerifyAccountRequest>
{
    public VerifyAccountRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(1400);
        RuleFor(x => x.EmailConfirmationToken).NotEmpty().MaximumLength(4096);
        RuleFor(x => x.ResetPasswordToken).NotEmpty().MaximumLength(4096);
        RuleFor(x => x.NewPassword).NotEmpty();
    }
}

public class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(1400);
        RuleFor(x => x.ResetPasswordToken).NotEmpty().MaximumLength(4096);
        RuleFor(x => x.NewPassword).NotEmpty();
    }
}

public class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty();
        RuleFor(x => x.NewPassword).NotEmpty();
    }
}

public class SendResetPasswordEmailRequestValidator : AbstractValidator<SendResetPasswordEmailRequest>
{
    public SendResetPasswordEmailRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(256).EmailAddress();
    }
}

public class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(256).EmailAddress();
        RuleFor(x => x.Password).NotEmpty();
    }
}

public sealed class GetUsersRequestValidator : AbstractValidator<GetUsersRequest>
{
    public GetUsersRequestValidator()
    {
        RuleFor(x => x.PageNumber).Must((x, _) => x.RequestedPageNumber >= AppConstants.Pagination.FirstPage && ((long)x.PageNumber - AppConstants.Pagination.FirstPage) * x.PageSize <= int.MaxValue)
            .WithMessage("The requested page is out of range.");
        RuleFor(x => x.PageSize).Must((x, _) => x.RequestedPageSize is >= AppConstants.Pagination.MinPageSize and <= AppConstants.Pagination.MaxPageSize)
            .WithMessage("The requested page size is out of range.");
        RuleFor(x => x.SearchTerm).Must(x => x is null || (x.Length <= 256 && !x.Any(char.IsControl)))
            .WithMessage("Use a search term of at most 256 characters with no control characters.");
        RuleFor(x => x.RoleId!).NotEmpty().SetValidator(new IdentifierValidator()).When(x => x.RoleId is not null);
        RuleFor(x => x.OrganisationId!).NotEmpty().SetValidator(new IdentifierValidator()).When(x => x.OrganisationId is not null);
        RuleFor(x => x.GenderId).GreaterThan(0).When(x => x.GenderId.HasValue);
        RuleFor(x => x.UserTypeId).GreaterThan(0).When(x => x.UserTypeId.HasValue);
        RuleFor(x => x.RoleTypeId).GreaterThan(0).When(x => x.RoleTypeId.HasValue);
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

public sealed class GetUserRequestValidator : AbstractValidator<GetUserRequest>
{
    public GetUserRequestValidator()
    {
        RuleFor(x => x.UserId).NotEmpty().SetValidator(new IdentifierValidator());
    }
}

public sealed class ToggleUsersStatusRequestValidator : AbstractValidator<ToggleUsersStatusRequest>
{
    public ToggleUsersStatusRequestValidator()
    {
        RuleFor(x => x.UserIds).NotEmpty();
        RuleForEach(x => x.UserIds).NotEmpty().SetValidator(new IdentifierValidator());
    }
}

public sealed class UnlockUsersRequestValidator : AbstractValidator<UnlockUsersRequest>
{
    public UnlockUsersRequestValidator()
    {
        RuleFor(x => x.UserIds).NotEmpty();
        RuleForEach(x => x.UserIds).NotEmpty().SetValidator(new IdentifierValidator());
    }
}