namespace Nexora.Models.Dtos.Requests;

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