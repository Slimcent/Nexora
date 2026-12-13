namespace Nexora.Models.Dtos.Requests;

public sealed class ChangeUserRoleRequest
{
    public string UserId { get; set; } = string.Empty;
    public string NewRoleId { get; set; } = string.Empty;
}