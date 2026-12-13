using Microsoft.AspNetCore.Identity;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.Identity;

public class ApplicationUserClaim : IdentityUserClaim<string>, ITracker, IAuditable
{
    public string? MenuId { get; set; }
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public ApplicationUser User { get; set; } = null!;
    public Menu? Menu { get; set; }
}