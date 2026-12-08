using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Nexora.Data.Infrastructure.Auditing;

public sealed class PendingAuditEntry
{
    public required EntityEntry Entry { get; init; }
    public EntityState State { get; init; }
    public required string EntityType { get; init; }
    public string? EntityId { get; set; }

    public Dictionary<string, object?> OldValues { get; } = new();
    public Dictionary<string, object?> NewValues { get; } = new();
}