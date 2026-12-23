using Nexora.Models.Entities.Menus;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.Identity;

public class UserClaimBlacklist : ITracker, IAuditable
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string? UserId { get; set; }
    public string Claim { get; set; } = string.Empty;
    public string? MenuId { get; set; }
    public string? OrganisationId { get; set; }
    public string? RoleId { get; set; }
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public virtual ApplicationUser User { get; set; } = null!;
    public virtual ApplicationRole? Role { get; set; }
    public virtual Menu? Menu { get; set; }
    public virtual Organisation? Organisation { get; set; }
}