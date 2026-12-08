using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Nexora.Models.Exceptions;
using Nexora.Models.Interfaces;

namespace Nexora.Data.Infrastructure.Tracking;

internal static class LookupProtectionHelper
{
    internal static void Validate(ChangeTracker tracker)
    {
        foreach (EntityEntry entry in PendingLookups(tracker))
        {
            Validate(entry, entry.GetDatabaseValues());
        }
    }

    internal static async Task ValidateAsync(ChangeTracker tracker, CancellationToken cancellationToken)
    {
        foreach (EntityEntry entry in PendingLookups(tracker))
        {
            Validate(entry, await entry.GetDatabaseValuesAsync(cancellationToken));
        }
    }

    private static EntityEntry[] PendingLookups(ChangeTracker tracker) => tracker.Entries()
        .Where(entry => entry.Entity is ISystemLookup && entry.State is EntityState.Modified or EntityState.Deleted)
        .ToArray();

    private static void Validate(EntityEntry entry, PropertyValues? stored)
    {
        if (stored is null)
        {
            return;
        }

        bool systemDefined = stored.GetValue<bool>(nameof(ISystemLookup.IsSystemDefined));
        PropertyEntry flag = entry.Property(nameof(ISystemLookup.IsSystemDefined));
        PropertyEntry code = entry.Property(nameof(ISystemLookup.Code));
        string storedCode = stored.GetValue<string>(nameof(ISystemLookup.Code));

        if (systemDefined)
        {
            string lookup = $"{entry.Metadata.ClrType.Name} '{storedCode}'";
            if (entry.State == EntityState.Deleted)
            {
                throw new ConflictException($"System-defined {lookup} cannot be deleted.");
            }

            if (code.IsModified && !string.Equals((string?)code.CurrentValue, storedCode, StringComparison.Ordinal))
            {
                throw new ConflictException($"The code of system-defined {lookup} cannot be changed.");
            }

            if (flag.IsModified && flag.CurrentValue is false)
            {
                throw new ConflictException($"System-defined {lookup} cannot be made unprotected.");
            }
        }

        // Match the protected state observed in the database, including for detached updates.
        bool writesFlag = flag.IsModified;
        if (!writesFlag && entry.State == EntityState.Modified)
        {
            flag.CurrentValue = systemDefined;
        }
        flag.OriginalValue = systemDefined;
        if (entry.State == EntityState.Modified)
        {
            flag.IsModified = writesFlag;
        }
    }
}