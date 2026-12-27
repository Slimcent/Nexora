using Nexora.Models.Configurations;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Data.SeedData;

internal static class SeedInvitationStatusData
{
    internal static Task SeedInvitationStatuses(SeedBatch batch, Seed seed, CancellationToken cancellationToken) =>
        batch.StageMissingLookups(batch.Context.InvitationStatuses, seed.InvitationStatuses, entry => entry.Code, entity => entity.Code,
            entry => new InvitationStatus { Code = entry.Code, IsSystemDefined = true, Name = entry.Name }, cancellationToken);
}