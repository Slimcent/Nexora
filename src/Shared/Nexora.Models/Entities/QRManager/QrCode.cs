using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.QRManager;

public class QrCode : ITracker, IAuditable
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string OrganisationId { get; set; } = string.Empty;
    public long QrCodeTypeId { get; set; }
    public string QrCodeTypeCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string WebsiteUrl { get; set; } = string.Empty;
    public string? PublicCode { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public QrCodeType Type { get; set; } = null!;
    public Organisation Organisation { get; set; } = null!;
    public ICollection<QrScanRecord> ScanRecords { get; set; } = new List<QrScanRecord>();
}