using Nexora.Models.Configurations;
using Nexora.Models.Entities.Auditing;

namespace Nexora.Data.SeedData;

internal static class SeedAuditData
{
    internal static Task SeedAuditOutcomes(SeedBatch batch, Seed seed, CancellationToken cancellationToken) =>
        batch.StageMissingLookups(batch.Context.AuditOutcomes, seed.AuditOutcomes, entry => entry.Code, entity => entity.Code,
            entry => new AuditOutcome { Code = entry.Code, IsSystemDefined = true, Name = entry.Name, Description = entry.Description }, cancellationToken);
}