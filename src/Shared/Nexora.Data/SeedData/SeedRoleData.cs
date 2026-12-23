using Nexora.Models.Constants;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Nexora.Data.Context;
using Nexora.Models.Configurations;
using Nexora.Models.Entities.Identity;

namespace Nexora.Data.SeedData;

internal static class SeedRoleData
{
    internal static async Task SeedRoles(SeedBatch batch, Seed seed, CancellationToken cancellationToken)
    {
        SeedBatch.ValidateDefinitionCodes(seed.Roles.Select(role => role.Code), nameof(ApplicationRole));
        NexoraDbContext context = batch.Context;
        IdentityErrorDescriber describer = new();
        UpperInvariantLookupNormalizer normalizer = new();
        using RoleStore<ApplicationRole, NexoraDbContext, string, ApplicationUserRole, ApplicationRoleClaim> store =
            new(context, describer) { AutoSaveChanges = false };
        // The definitions and normalised names are validated in batches before roles are staged.
        using RoleManager<ApplicationRole> manager = new(store, [], normalizer,
            describer, NullLogger<RoleManager<ApplicationRole>>.Instance);

        IReadOnlyDictionary<string, (long? Id, RoleType? Tracked)> types = await batch.ReadRoleTypes(cancellationToken);
        IReadOnlyDictionary<string, (long RoleTypeId, string? NormalizedName, ApplicationRole? Tracked)> existing =
            await batch.ReadRoles(cancellationToken);
        HashSet<string?> names = existing.Values.Select(role => role.NormalizedName).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach ((string code, string name, string description, string roleTypeCode) in seed.Roles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!types.TryGetValue(roleTypeCode, out (long? Id, RoleType? Tracked) type))
            {
                throw new InvalidOperationException($"Role {code} requires lookup role type {roleTypeCode}.");
            }

            if (existing.TryGetValue(code, out (long RoleTypeId, string? NormalizedName, ApplicationRole? Tracked) current))
            {
                bool matches = current.Tracked?.RoleType is RoleType parent
                    ? string.Equals(parent.Code, roleTypeCode, StringComparison.OrdinalIgnoreCase)
                    : current.RoleTypeId == type.Id;
                if (!matches)
                {
                    throw new InvalidOperationException($"The existing Identity role {code} conflicts with its foundation role type.");
                }

                continue;
            }

            if (!names.Add(normalizer.NormalizeName(name)))
            {
                throw new InvalidOperationException($"The foundation role {code} conflicts with an existing Identity role name.");
            }

            ApplicationRole role = new()
            {
                Code = code,
                IsSystemDefined = true,
                Name = name,
                Description = description
            };
            if (type.Tracked is not null)
            {
                role.RoleType = type.Tracked;
            }
            else
            {
                role.RoleTypeId = type.Id!.Value;
            }

            IdentityResult result = await manager.CreateAsync(role);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException($"The foundation role {name} could not be created. {string.Join(", ", result.Errors.Select(error => error.Code))}");
            }
        }
    }

    internal static async Task StandardiseSystemRoleNames(SeedBatch batch, Seed seed, CancellationToken cancellationToken)
    {
        Dictionary<string, string> names = Seed.Foundation.Roles.ToDictionary(x => x.Code, x => x.Name, StringComparer.OrdinalIgnoreCase);

        List<ApplicationRole> roles = batch.Context.Roles.Local.Where(x => x.IsSystemDefined && names.ContainsKey(x.Code)).ToList();
        string[] codes = names.Keys.Except(roles.Select(x => x.Code), StringComparer.OrdinalIgnoreCase).ToArray();
        if (codes.Length > 0)
        {
            roles.AddRange(await batch.Context.Roles.AsTracking()
                .Where(x => x.IsSystemDefined && codes.Contains(x.Code)).ToListAsync(cancellationToken));
        }

        UpperInvariantLookupNormalizer normalizer = new();
        foreach (ApplicationRole role in roles)
        {
            role.Name = names[role.Code];
            role.NormalizedName = normalizer.NormalizeName(role.Name);
        }
    }
}
