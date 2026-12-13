namespace Nexora.Models.Dtos.Requests;

public sealed class UserRequest
{
    public string UserId { get; set; } = string.Empty;
    public string? OrganisationId { get; set; }
}