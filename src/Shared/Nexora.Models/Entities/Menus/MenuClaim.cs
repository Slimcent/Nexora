
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.Menus;

public class MenuClaim : ITracker, IAuditable
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string MenuId { get; set; } = string.Empty;
    public string PermissionId { get; set; } = string.Empty;
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public virtual Menu Menu { get; set; } = null!;
    public virtual Permission Permission { get; set; } = null!;
}