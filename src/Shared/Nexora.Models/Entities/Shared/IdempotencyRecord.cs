using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Models.Entities.Shared;

public class IdempotencyRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string OrganisationId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string Operation { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
    public byte[] RequestHash { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public int? ResponseStatusCode { get; set; }
    public string? ResourceId { get; set; }
    public Organisation Organisation { get; set; } = null!;
    public ApplicationUser User { get; set; } = null!;
}
