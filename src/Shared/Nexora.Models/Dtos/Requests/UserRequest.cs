using Microsoft.AspNetCore.Mvc;
using Nexora.Models.Interfaces;
using Nexora.Models.ModelBinding;
using Nexora.Models.Pagination;
using System.ComponentModel.DataAnnotations;

namespace Nexora.Models.Dtos.Requests;

public sealed class UserRequest
{
    [ModelBinder(BinderType = typeof(SingleQueryValueBinder))]
    public string UserId { get; set; } = string.Empty;

    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? OrganisationId { get; set; }
}

public class CreateUserEmailRequest
{
    public string? UserId { get; set; }
    public string? FirstName { get; set; }
    public string? Email { get; set; }
    public string? EmailConfirmationToken { get; set; }
    public string? ResetPasswordToken { get; set; }
}

/// <summary>
/// Represents the common information required to create a user.
/// </summary>
public class CreateUserRequest
{
    /// <summary>
    /// The user's first name.
    /// </summary>
    /// <example>John</example>
    public required string FirstName { get; set; }

    /// <summary>
    /// The user's last name.
    /// </summary>
    /// <example>Doe</example>
    public required string LastName { get; set; }

    /// <summary>
    /// The user's email address.
    /// </summary>
    /// <example>john.doe@example.com</example>
    public required string Email { get; set; }

    /// <summary>
    /// The user's password.
    /// </summary>
    /// <example>SecurePassword123!</example>
    public required string Password { get; set; }

    /// <summary>
    /// The user's telephone number.
    /// </summary>
    /// <example>08034567890</example>
    public required string PhoneNumber { get; set; }

    /// <summary>
    /// The identifier of the user's gender.
    /// </summary>
    /// <example>1</example>
    public required int GenderId { get; set; }

    /// <summary>
    /// The identifier of the user type.
    /// </summary>
    /// <example>2</example>
    public required int UserTypeId { get; set; }

    /// <summary>
    /// The role assigned to the user.
    /// </summary>
    /// <example>Student</example>
    public required string RoleId { get; set; }
}

public class UpdateRecoveryEmailRequest
{
    public string Email { get; set; } = string.Empty;
}

public class ChangeEmailRequest
{
    public string NewEmail { get; set; } = string.Empty;
}

public class ChangeEmailRequestDto
{
    public string NewEmail { get; set; } = string.Empty;
    public string Token { get; set; } = string.Empty;
}

public record SendChangeEmailRequest(string UserId, string NewEmail);

public class VerifyAccountRequest
{
    public string Email { get; set; } = string.Empty;
    public string EmailConfirmationToken { get; set; } = string.Empty;
    public string ResetPasswordToken { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
}

public class ResetPasswordRequest
{
    public string Email { get; set; } = string.Empty;
    public string ResetPasswordToken { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
}

public class ChangePasswordRequest
{
    public string CurrentPassword { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
}

public class SendResetPasswordEmailRequest
{
    public string Email { get; set; } = string.Empty;
}

public class LoginRequest
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

public class GetUsersRequest : RequestParameters
{
    public long? UserTypeId { get; set; }
    public string? RoleId { get; set; }
    public long? RoleTypeId { get; set; }
    public string? OrganisationId { get; set; }
    public long? GenderId { get; set; }
    public bool? Active { get; set; }
    public bool? EmailConfirmed { get; set; }
    public string? StartDate { get; set; }
    public string? EndDate { get; set; }
}

public class GetUserRequest
{
    [ModelBinder(BinderType = typeof(SingleQueryValueBinder))]
    public string UserId { get; set; } = string.Empty;
}

public class ToggleUsersStatusRequest
{
    public List<string> UserIds { get; set; } = [];
}

public class UnlockUsersRequest
{
    public List<string> UserIds { get; set; } = [];
}