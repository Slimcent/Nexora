using System.Text.Json.Serialization;
using Nexora.Models.Pagination;

namespace Nexora.Models.Dtos.Requests;

public sealed class GetOrganisationRequest
{
    public string OrganisationId { get; set; } = string.Empty;
}

public sealed class GetUserOrganisationsRequest
{
    public string UserId { get; set; } = string.Empty;
}

public sealed class GetOrganisationsRequest : RequestParameters
{
    public bool? Active { get; set; }
    public string? PlanId { get; set; }
    public long? SubscriptionStatusId { get; set; }
    public string? StartDate { get; set; }
    public string? EndDate { get; set; }
}

public sealed class GetOrganisationMembersRequest : RequestParameters
{
    public string OrganisationId { get; set; } = string.Empty;
    public string? RoleId { get; set; }
    public bool? Active { get; set; }
    public string? StartDate { get; set; }
    public string? EndDate { get; set; }
}

public sealed class GetOrganisationMemberRequest
{
    public string OrganisationId { get; set; } = string.Empty;
    public string MembershipId { get; set; } = string.Empty;
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateOrganisationRequest
{
    public required string OrganisationId { get; set; }
    public required string Name { get; set; }
    public string? Description
    {
        get;
        set
        {
            field = value;
            HasDescription = true;
        }
    }

    internal bool HasDescription { get; private set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ToggleOrganisationStatusRequest
{
    public required string OrganisationId { get; set; }
}