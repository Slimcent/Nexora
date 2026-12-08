using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexora.Data.Infrastructure.Auditing;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Auditing;

namespace Nexora.Data.Extensions;

internal static class AuditTrailContextExtensions
{
    internal static IEnumerable<AuditTrail> CreateAuditTrails(this List<PendingAuditEntry> entries, AuditMetadata metadata, int outcomeId, DateTime utcNow)
    {
        foreach (PendingAuditEntry entry in entries)
        {
            if (entry.State == EntityState.Added)
            {
                entry.EntityId = entry.Entry.GetEntityId();
                foreach (string property in entry.NewValues.Keys.ToArray())
                {
                    entry.NewValues[property] = entry.Entry.Property(property).CurrentValue;
                }
            }

            string eventName = entry.State switch
            {
                EntityState.Added => AppConstants.Auditing.CreatedEvent,
                EntityState.Modified => AppConstants.Auditing.UpdatedEvent,
                EntityState.Deleted => AppConstants.Auditing.DeletedEvent,
                _ => throw new InvalidOperationException("Unsupported audit entry state.")
            };

            AuditTrail audit = new()
            {
                ActorUserId = metadata.ActorUserId,
                ActorUsername = metadata.ActorUsername,
                EndpointName = metadata.EndpointName,
                EventName = eventName,
                HttpMethod = metadata.HttpMethod,
                EntityType = entry.EntityType,
                EntityId = entry.EntityId,
                OutcomeId = outcomeId,
                Description = $"{entry.EntityType} {entry.EntityId} was {eventName.ToLowerInvariant()} by {metadata.ActorUsername ?? "the system"}.",
                OldValues = entry.OldValues.Count == 0 ? null : JsonSerializer.Serialize(entry.OldValues),
                NewValues = entry.NewValues.Count == 0 ? null : JsonSerializer.Serialize(entry.NewValues),
                IpAddress = metadata.IpAddress,
                UserAgent = metadata.UserAgent,
                CorrelationId = metadata.CorrelationId,
                CreatedAt = utcNow
            };

            if (metadata.IpCountry is not null || metadata.IpRegion is not null || metadata.IpCity is not null
                || metadata.IpLatitude.HasValue || metadata.IpLongitude.HasValue
                || (metadata.DeviceLatitude.HasValue && metadata.DeviceLongitude.HasValue))
            {
                audit.Location = new AuditLocation
                {
                    AuditTrailId = audit.Id,
                    IpCountry = metadata.IpCountry,
                    IpRegion = metadata.IpRegion,
                    IpCity = metadata.IpCity,
                    IpLatitude = metadata.IpLatitude,
                    IpLongitude = metadata.IpLongitude,
                    DeviceLatitude = metadata.DeviceLatitude,
                    DeviceLongitude = metadata.DeviceLongitude,
                    DeviceAccuracyMeters = metadata.DeviceAccuracyMeters,
                    DeviceLocationCapturedAt = metadata.DeviceLocationCapturedAt,
                    AuditTrail = audit
                };
            }

            yield return audit;
        }
    }
}