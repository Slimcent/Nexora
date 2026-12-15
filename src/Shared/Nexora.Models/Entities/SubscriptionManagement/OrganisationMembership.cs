using Nexora.Models.Entities.Identity;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.SubscriptionManagement;

public class OrganisationMembership : ITracker, IAuditable
{
    // Connects a user to a company and identifies their role

    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string OrganisationId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string RoleId { get; set; } = string.Empty;
    public bool Active { get; set; } = true;
    public bool IsCurrent { get; set; }
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public Organisation Organisation { get; set; } = null!;
    public ApplicationUser User { get; set; } = null!;
    public ApplicationRole Role { get; set; } = null!;
    public ICollection<OrganisationUserClaim> UserPermissions { get; } = new List<OrganisationUserClaim>();
}