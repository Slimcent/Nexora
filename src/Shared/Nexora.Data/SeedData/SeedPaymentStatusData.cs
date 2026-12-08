using Nexora.Models.Configurations;
using Nexora.Models.Entities.Payments;

namespace Nexora.Data.SeedData;

internal static class SeedPaymentStatusData
{
    internal static Task SeedPaymentStatuses(SeedBatch batch, Seed seed, CancellationToken cancellationToken) =>
        batch.StageMissingLookups(batch.Context.PaymentStatuses, seed.PaymentStatuses, entry => entry.Code, entity => entity.Code,
            entry => new PaymentStatus { Code = entry.Code, IsSystemDefined = true, Name = entry.Name }, cancellationToken);
}