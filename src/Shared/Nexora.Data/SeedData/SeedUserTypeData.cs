using Nexora.Models.Configurations;
using Nexora.Models.Entities.Identity;

namespace Nexora.Data.SeedData;

internal static class SeedUserTypeData
{
    internal static Task SeedUserTypes(SeedBatch batch, Seed seed, CancellationToken cancellationToken) =>
        batch.StageMissingLookups(batch.Context.UserTypes, seed.UserTypes, entry => entry.Code, entity => entity.Code,
            entry => new UserType { Code = entry.Code, IsSystemDefined = true, Name = entry.Name }, cancellationToken);
}