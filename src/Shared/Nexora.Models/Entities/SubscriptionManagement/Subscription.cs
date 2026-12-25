using Nexora.Models.Entities.Payments;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.SubscriptionManagement;

public class Subscription : ITracker, IAuditable
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string OrganisationId { get; set; } = string.Empty;
    public string PlanId { get; set; } = string.Empty;
    public long SubscriptionStatusId { get; set; }
    public bool IsCurrent { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset? EndsAt { get; set; }
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public Organisation Organisation { get; set; } = null!;
    public Plan Plan { get; set; } = null!;
    public SubscriptionStatus Status { get; set; } = null!;
    public ICollection<SubscriptionHistory> Histories { get; set; } = new List<SubscriptionHistory>();
    public ICollection<Invoice> Invoices { get; set; } = new List<Invoice>();
}