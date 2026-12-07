using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Nexora.Data.Interfaces;
using Nexora.Models.Interfaces;

namespace Nexora.Data.Infrastructure.Tracking;

internal static class TrackerHelper
{
    internal static void Apply(ChangeTracker changeTracker, ICurrentUser? currentUser, DateTime utcNow)
    {
        string? userId = currentUser?.IsAuthenticated == true ? currentUser.UserId : null;
        userId = string.IsNullOrWhiteSpace(userId) ? null : userId;

        foreach (EntityEntry<ITracker> entry in changeTracker.Entries<ITracker>().ToArray())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = utcNow;
                entry.Entity.CreatedBy = userId ?? entry.Entity.CreatedBy;
                entry.Entity.UpdatedAt = utcNow;
                entry.Entity.UpdatedBy = entry.Entity.CreatedBy;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Property(entity => entity.UpdatedAt).CurrentValue = utcNow;
                Preserve(entry.Property(entity => entity.CreatedAt));
                Preserve(entry.Property(entity => entity.CreatedBy));

                PropertyEntry<ITracker, string?> updatedBy = entry.Property(entity => entity.UpdatedBy);
                if (userId is null)
                {
                    Preserve(updatedBy);
                }
                else
                {
                    updatedBy.CurrentValue = userId;
                }
            }
        }
    }

    private static void Preserve<TProperty>(PropertyEntry<ITracker, TProperty> property)
    {
        property.CurrentValue = property.OriginalValue;
        property.IsModified = false;
    }
}
