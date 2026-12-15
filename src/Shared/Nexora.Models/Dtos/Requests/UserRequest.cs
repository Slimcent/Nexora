using Nexora.Models.Interfaces;

namespace Nexora.Models.Dtos.Requests;

public sealed class UserRequest : ISharedAuthorizationRequest
{
    public string UserId { get; set; } = string.Empty;
    public string? OrganisationId { get; set; }
}