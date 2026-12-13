using Nexora.Models.Entities.Identity;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.SubscriptionManagement;

public class OrganisationInvitation : ITracker
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string OrganisationId { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? RoleId { get; set; }
    public byte[] TokenHash { get; set; } = [];
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? AcceptedAt { get; set; }
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Organisation Organisation { get; set; } = null!;
    public ApplicationRole? Role { get; set; }
}