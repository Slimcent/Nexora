using Nexora.Models.Entities.SubscriptionManagement;
using Microsoft.AspNetCore.Identity;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.Identity;

public class ApplicationRole : IdentityRole<string>, ITracker, IAuditable, ISystemLookup
{
    public override string Id { get; set; } = Guid.NewGuid().ToString();
    public long RoleTypeId { get; set; }
    public string Code { get; set; } = string.Empty;
    public bool IsSystemDefined { get; set; }
    public string Description { get; set; } = string.Empty;
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public RoleType RoleType { get; set; } = null!;
    public ICollection<ApplicationUserRole> UserRoles { get; set; } = new List<ApplicationUserRole>();
    public ICollection<ApplicationRoleClaim> RoleClaims { get; set; } = new List<ApplicationRoleClaim>();
    public ICollection<OrganisationInvitation> OrganisationInvitations { get; set; } = new List<OrganisationInvitation>();
}