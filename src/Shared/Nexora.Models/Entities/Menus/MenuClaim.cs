
using Nexora.Models.Entities.Identity;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.Menus;

public class MenuClaim : ITracker, IAuditable
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string MenuId { get; set; } = string.Empty;
    public long RoleTypeId { get; set; }
    public string ClaimValue { get; set; } = string.Empty;
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public Menu Menu { get; set; } = null!;
    public RoleType RoleType { get; set; } = null!;
}