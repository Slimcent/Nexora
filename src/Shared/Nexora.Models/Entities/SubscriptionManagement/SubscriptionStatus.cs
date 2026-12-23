using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.SubscriptionManagement;

public class SubscriptionStatus : ITracker, ISystemLookup
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public bool IsSystemDefined { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<Subscription> Subscriptions { get; set; } = new List<Subscription>();
    public ICollection<SubscriptionHistory> HistoriesFromStatus { get; set; } = new List<SubscriptionHistory>();
    public ICollection<SubscriptionHistory> HistoriesToStatus { get; set; } = new List<SubscriptionHistory>();
}