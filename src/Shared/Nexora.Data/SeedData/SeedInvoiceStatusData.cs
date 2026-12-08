using Nexora.Models.Configurations;
using Nexora.Models.Entities.Payments;

namespace Nexora.Data.SeedData;

internal static class SeedInvoiceStatusData
{
    internal static Task SeedInvoiceStatuses(SeedBatch batch, Seed seed, CancellationToken cancellationToken) =>
        batch.StageMissingLookups(batch.Context.InvoiceStatuses, seed.InvoiceStatuses, entry => entry.Code, entity => entity.Code,
            entry => new InvoiceStatus { Code = entry.Code, IsSystemDefined = true, Name = entry.Name }, cancellationToken);
}