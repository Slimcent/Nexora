using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.SubscriptionManagement;

// Subscription packages offered by Nexora
public class Plan : ITracker, IAuditable
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<Subscription> Subscriptions { get; set; } = new List<Subscription>();
    public PlanEntitlement? Entitlement { get; set; }
    public ICollection<SubscriptionHistory> HistoriesFromPlan { get; set; } = new List<SubscriptionHistory>();
    public ICollection<SubscriptionHistory> HistoriesToPlan { get; set; } = new List<SubscriptionHistory>();
}