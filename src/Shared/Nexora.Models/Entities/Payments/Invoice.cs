using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.Payments;

public class Invoice : ITracker, IAuditable
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string SubscriptionId { get; set; } = string.Empty;
    public long InvoiceStatusId { get; set; }
    public string Number { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = string.Empty;
    public DateTimeOffset IssuedAt { get; set; }
    public DateTimeOffset? DueAt { get; set; }

    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public Subscription Subscription { get; set; } = null!;
    public InvoiceStatus Status { get; set; } = null!;
}