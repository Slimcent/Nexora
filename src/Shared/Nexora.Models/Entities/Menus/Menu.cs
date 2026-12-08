using Nexora.Models.Entities.Identity;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.Menus;

public class Menu : ITracker, IAuditable
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public long RoleTypeId { get; set; }
    public string? ParentMenuId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Url { get; set; }
    public string? Icon { get; set; }
    public int OrderId { get; set; }

    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public Menu? ParentMenu { get; set; }
    public RoleType RoleType { get; set; } = null!;
    public ICollection<Menu> SubMenus { get; } = new List<Menu>();
    public ICollection<MenuClaim> MenuClaims { get; } = new List<MenuClaim>();
}