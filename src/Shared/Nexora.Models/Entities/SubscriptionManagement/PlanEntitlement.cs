using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.SubscriptionManagement;

// What each plan should have access to, and limits on those features
public class PlanEntitlement : ITracker, IAuditable
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string PlanId { get; set; } = string.Empty;
    public long? MaxStaticQrCodes { get; set; }
    public long? MaxDynamicQrCodes { get; set; }
    public bool AdvancedAnalyticsEnabled { get; set; }
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public Plan Plan { get; set; } = null!;
}