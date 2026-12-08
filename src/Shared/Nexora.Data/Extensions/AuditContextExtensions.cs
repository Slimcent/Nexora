using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Nexora.Data.Infrastructure.Auditing;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Auditing;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Entities.Payments;
using Nexora.Models.Entities.QRManager;
using Nexora.Models.Interfaces;

namespace Nexora.Data.Extensions;

internal static class AuditContextExtensions
{
    private static readonly HashSet<string> InfrastructureProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        nameof(ITracker.CreatedAt), nameof(ITracker.UpdatedAt), nameof(ITracker.CreatedBy), nameof(ITracker.UpdatedBy),
        nameof(ApplicationUser.SecurityStamp), nameof(ApplicationUser.ConcurrencyStamp),
        AppConstants.Auditing.RowVersionProperty, nameof(ApplicationUser.NormalizedEmail), nameof(ApplicationUser.NormalizedUserName)
    };

    private static readonly HashSet<string> SensitiveProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        nameof(ApplicationUser.Email), nameof(ApplicationUser.PhoneNumber), nameof(ApplicationUser.FirstName),
        nameof(ApplicationUser.GenderId),
        nameof(ApplicationUser.LastName), nameof(ApplicationUser.UserName), nameof(ApplicationUserClaim.ClaimValue),
        nameof(QrCode.PublicCode), nameof(QrCode.WebsiteUrl), nameof(Menu.Url),
        nameof(Payment.ProviderReference), nameof(RefreshToken.RevocationReason)
    };

    internal static EntityEntry[] GetAuditableChanges(this ChangeTracker tracker) =>
        tracker.Entries().Where(entry => entry.Entity is IAuditable
            && entry.Entity is not (AuditTrail or AuditLocation or AuditOutcome)
            && entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();

    internal static List<PendingAuditEntry> PrepareAuditEntries(this EntityEntry[] entries, Func<object, bool> hasOriginalValues)
    {
        List<PendingAuditEntry> auditEntries = new(entries.Length);
        foreach ((EntityEntry entry, PropertyEntry[] properties) in GetCandidates(entries))
        {
            PropertyValues? databaseValues = NeedsDatabaseValues(entry, hasOriginalValues) ? entry.GetDatabaseValues() : null;
            AddPendingEntry(auditEntries, entry, properties, databaseValues);
        }

        return auditEntries;
    }

    internal static async ValueTask<List<PendingAuditEntry>> PrepareAuditEntriesAsync(this EntityEntry[] entries,
        Func<object, bool> hasOriginalValues, CancellationToken cancellationToken)
    {
        List<PendingAuditEntry> auditEntries = new(entries.Length);
        foreach ((EntityEntry entry, PropertyEntry[] properties) in GetCandidates(entries))
        {
            PropertyValues? databaseValues = NeedsDatabaseValues(entry, hasOriginalValues)
                ? await entry.GetDatabaseValuesAsync(cancellationToken) : null;
            AddPendingEntry(auditEntries, entry, properties, databaseValues);
        }

        return auditEntries;
    }

    private static bool NeedsDatabaseValues(EntityEntry entry, Func<object, bool> hasOriginalValues) =>
        entry.State != EntityState.Added && !hasOriginalValues(entry.Entity);

    private static IEnumerable<(EntityEntry Entry, PropertyEntry[] Properties)> GetCandidates(EntityEntry[] entries)
    {
        foreach (EntityEntry entry in entries)
        {
            PropertyEntry[] properties = entry.Properties.Where(property => !property.Metadata.IsPrimaryKey()
                && !InfrastructureProperties.Contains(property.Metadata.Name)
                && (entry.State != EntityState.Modified || property.IsModified)).ToArray();

            if (entry.State != EntityState.Modified || properties.Length > 0)
            {
                yield return (entry, properties);
            }
        }
    }

    private static void AddPendingEntry(List<PendingAuditEntry> auditEntries, EntityEntry entry,
        PropertyEntry[] properties, PropertyValues? databaseValues)
    {
        PendingAuditEntry pending = new()
        {
            Entry = entry,
            State = entry.State,
            EntityType = entry.Metadata.ClrType.Name,
            EntityId = entry.State == EntityState.Added ? null : entry.GetEntityId(entry.State == EntityState.Deleted)
        };

        bool changed = entry.State != EntityState.Modified;
        foreach (PropertyEntry property in properties)
        {
            string name = property.Metadata.Name;
            object? original = databaseValues is null ? property.OriginalValue : databaseValues[name];
            object? current = property.CurrentValue;
            if (entry.State == EntityState.Modified && property.Metadata.GetValueComparer().Equals(original, current))
            {
                continue;
            }

            changed = true;
            if (IsSensitive(name))
            {
                continue;
            }

            if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                pending.OldValues[name] = original;
            }

            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                pending.NewValues[name] = current;
            }
        }

        if (changed)
        {
            auditEntries.Add(pending);
        }
    }

    internal static string GetEntityId(this EntityEntry entry, bool original = false)
    {
        IKey key = entry.Metadata.FindPrimaryKey() ?? throw new InvalidOperationException("An auditable entity requires a primary key.");
        string[] values = key.Properties.Select(property =>
        {
            PropertyEntry keyEntry = entry.Property(property.Name);
            object? value = original ? keyEntry.OriginalValue : keyEntry.CurrentValue;
            return !keyEntry.IsTemporary && value is not null
                ? Convert.ToString(value, CultureInfo.InvariantCulture)!
                : throw new InvalidOperationException("An auditable entity has no permanent identifier.");
        }).ToArray();

        return values.Length == 1 ? values[0] : JsonSerializer.Serialize(values);
    }

    private static bool IsSensitive(string name) =>
        SensitiveProperties.Contains(name)
        || AppConstants.Auditing.SensitiveKeywords.Any(keyword => name.Contains(keyword, StringComparison.OrdinalIgnoreCase));
}