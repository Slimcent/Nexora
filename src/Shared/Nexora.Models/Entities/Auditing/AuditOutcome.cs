using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.Auditing;

public class AuditOutcome : ITracker, ISystemLookup
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public bool IsSystemDefined { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<AuditTrail> AuditTrails { get; } = new List<AuditTrail>();
}