using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.QRManager;

public class OrganisationQrUsage : ITracker
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string OrganisationId { get; set; } = string.Empty;
    public long StaticCount { get; set; }
    public long DynamicCount { get; set; }
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public virtual Organisation Organisation { get; set; } = null!;
}
