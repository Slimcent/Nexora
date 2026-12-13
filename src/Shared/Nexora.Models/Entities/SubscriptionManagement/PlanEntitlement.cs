using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.SubscriptionManagement;

public class PlanEntitlement : ITracker, IAuditable
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string PlanId { get; set; } = string.Empty;
    public string FeatureId { get; set; } = string.Empty;
    public bool Enabled { get; set; }
    public long? Limit { get; set; }
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public Plan Plan { get; set; } = null!;
    public Feature Feature { get; set; } = null!;
}