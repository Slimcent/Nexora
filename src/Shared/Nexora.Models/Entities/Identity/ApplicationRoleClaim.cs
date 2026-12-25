using Microsoft.AspNetCore.Identity;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Interfaces;
using System.Security.Claims;

namespace Nexora.Models.Entities.Identity;

public class ApplicationRoleClaim : IdentityRoleClaim<string>, ITracker, IAuditable
{
    public override string? ClaimType { get; set; } = ClaimTypes.Name;
    public string? MenuId { get; set; }
    public bool Active { get; set; }
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Menu? Menu { get; set; }
    public virtual ApplicationRole? Role { get; set; }
}