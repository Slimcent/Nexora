namespace Nexora.Models.Dtos.Requests;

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