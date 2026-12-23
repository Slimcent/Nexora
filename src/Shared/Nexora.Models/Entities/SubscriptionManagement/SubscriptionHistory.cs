using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.SubscriptionManagement;

public class SubscriptionHistory : ITracker
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string SubscriptionId { get; set; } = string.Empty;
    public string? PreviousPlanId { get; set; }
    public string NewPlanId { get; set; } = string.Empty;
    public long? PreviousStatusId { get; set; }
    public long NewStatusId { get; set; }
    public DateTimeOffset EffectiveAt { get; set; }
    public string? Reason { get; set; }
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public Subscription Subscription { get; set; } = null!;
    public Plan? PreviousPlan { get; set; }
    public Plan NewPlan { get; set; } = null!;
    public SubscriptionStatus? PreviousStatus { get; set; }
    public SubscriptionStatus NewStatus { get; set; } = null!;
}