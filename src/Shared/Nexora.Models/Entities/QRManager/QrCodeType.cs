using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.QRManager;

public class QrCodeType : ITracker, ISystemLookup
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
    public ICollection<QrCode> QrCodes { get; set; } = new List<QrCode>();
}