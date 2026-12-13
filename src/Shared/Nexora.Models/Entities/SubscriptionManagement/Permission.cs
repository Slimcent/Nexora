using Nexora.Models.Entities.Identity;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.SubscriptionManagement;

public class Permission : ITracker, IAuditable
{
    // Defines an available action within the system

    public string Id { get; set; } = Guid.NewGuid().ToString();
    public long RoleTypeId { get; set; }
    public string ClaimValue { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public RoleType RoleType { get; set; } = null!;
}