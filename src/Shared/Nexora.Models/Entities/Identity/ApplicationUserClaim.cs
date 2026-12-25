using Microsoft.AspNetCore.Identity;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Interfaces;
using System.Security.Claims;

namespace Nexora.Models.Entities.Identity;

public class ApplicationUserClaim : IdentityUserClaim<string>, ITracker, IAuditable
{
    public override string? ClaimType { get; set; } = ClaimTypes.Name;
    public string? MenuId { get; set; }
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? OrganisationMembershipId { get; set; }
    public ApplicationUser User { get; set; } = null!;
    public OrganisationMembership? OrganisationMembership { get; set; }
    public Menu? Menu { get; set; }
}