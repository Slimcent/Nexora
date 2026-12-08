using Nexora.Models.Configurations;
using Nexora.Models.Entities.Identity;

namespace Nexora.Data.SeedData;

internal static class SeedRoleTypeData
{
    internal static Task SeedRoleTypes(SeedBatch batch, Seed seed, CancellationToken cancellationToken) =>
        batch.StageMissingLookups(batch.Context.RoleTypes, seed.RoleTypes, entry => entry.Code, entity => entity.Code,
            entry => new RoleType { Code = entry.Code, IsSystemDefined = true, Name = entry.Name }, cancellationToken);
}