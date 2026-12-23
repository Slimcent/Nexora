using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Nexora.Models.Interfaces;
using Nexora.Models.ModelBinding;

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
