using Nexora.Models.Entities.Identity;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.SubscriptionManagement;

/// <summary>Permissions assigned to one shared role in one organisation only.</summary>
public class OrganisationRolePermission : ITracker, IAuditable
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string OrganisationId { get; set; } = string.Empty;
    public string RoleId { get; set; } = string.Empty;
    public string PermissionId { get; set; } = string.Empty;
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public Organisation Organisation { get; set; } = null!;
    public ApplicationRole Role { get; set; } = null!;
    public Permission Permission { get; set; } = null!;
}