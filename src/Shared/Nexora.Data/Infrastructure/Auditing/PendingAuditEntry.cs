using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Nexora.Data.Infrastructure.Auditing;

public class PendingAuditEntry
{
    public EntityEntry Entry { get; set; } = null!;
    public EntityState State { get; set; }
    public string EntityType { get; set; } = string.Empty;
    public string? EntityId { get; set; }

    public Dictionary<string, object?> OldValues { get; set; } = new();
    public Dictionary<string, object?> NewValues { get; set; } = new();
}
