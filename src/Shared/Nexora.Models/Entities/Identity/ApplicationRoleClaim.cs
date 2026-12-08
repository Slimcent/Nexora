using Microsoft.AspNetCore.Identity;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.Identity;

public class ApplicationRoleClaim : IdentityRoleClaim<string>, ITracker, IAuditable
{
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public ApplicationRole Role { get; set; } = null!;
}