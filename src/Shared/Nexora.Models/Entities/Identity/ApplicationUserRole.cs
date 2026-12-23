using Microsoft.AspNetCore.Identity;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.Identity;

public class ApplicationUserRole : IdentityUserRole<string>, ITracker, IAuditable
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string? OrganisationMembershipId { get; set; }
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public ApplicationUser User { get; set; } = null!;
    public ApplicationRole Role { get; set; } = null!;
    public OrganisationMembership? OrganisationMembership { get; set; }
}