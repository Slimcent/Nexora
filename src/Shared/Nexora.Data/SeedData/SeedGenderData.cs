using Nexora.Models.Configurations;
using Nexora.Models.Entities.Identity;

namespace Nexora.Data.SeedData;

internal static class SeedGenderData
{
    internal static Task SeedGenders(SeedBatch batch, Seed seed, CancellationToken cancellationToken) =>
        batch.StageMissingLookups(batch.Context.Genders, seed.Genders, entry => entry.Code, entity => entity.Code,
            entry => new Gender { Code = entry.Code, IsSystemDefined = true, Name = entry.Name }, cancellationToken);
}