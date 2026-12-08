using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.SubscriptionManagement;

public class OrganisationUserPermission : ITracker, IAuditable
{
    public string OrganisationMembershipId { get; set; } = string.Empty;
    public string PermissionId { get; set; } = string.Empty;
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public Permission Permission { get; set; } = null!;
    public OrganisationMembership OrganisationMembership { get; set; } = null!;
}