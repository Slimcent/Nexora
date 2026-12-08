using Nexora.Models.Configurations;
using Nexora.Models.Entities.QRManager;

namespace Nexora.Data.SeedData;

internal static class SeedQrCodeTypeData
{
    internal static Task SeedQrCodeTypes(SeedBatch batch, Seed seed, CancellationToken cancellationToken) =>
        batch.StageMissingLookups(batch.Context.QrCodeTypes, seed.QrCodeTypes, entry => entry.Code, entity => entity.Code,
            entry => new QrCodeType { Code = entry.Code, IsSystemDefined = true, Name = entry.Name }, cancellationToken);
}