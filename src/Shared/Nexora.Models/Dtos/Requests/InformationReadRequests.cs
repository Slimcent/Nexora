using Nexora.Models.Interfaces;

namespace Nexora.Models.Dtos.Requests;

public sealed class GetStaffRequest
{
    public string UserId { get; set; } = string.Empty;
}

public sealed class GetOrganisationRequest
{
    public string OrganisationId { get; set; } = string.Empty;
}

public sealed class GetUserOrganisationsRequest
{
    public string UserId { get; set; } = string.Empty;
}
