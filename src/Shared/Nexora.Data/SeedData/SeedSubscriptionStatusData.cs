using Nexora.Models.Configurations;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Data.SeedData;

internal static class SeedSubscriptionStatusData
{
    internal static Task SeedSubscriptionStatuses(SeedBatch batch, Seed seed, CancellationToken cancellationToken) =>
        batch.StageMissingLookups(batch.Context.SubscriptionStatuses, seed.SubscriptionStatuses, entry => entry.Code, entity => entity.Code,
            entry => new SubscriptionStatus { Code = entry.Code, IsSystemDefined = true, Name = entry.Name }, cancellationToken);
}