using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Nexora.Data.Context;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Identity;

namespace Nexora.Data.SeedData;

internal sealed class SeedBatch
{
    private readonly Dictionary<Type, (HashSet<string> Codes, Func<string[]> ReadAddedCodes)> _lookupCodes = new();
    private Dictionary<long, string>? _roleTypes;
    private Dictionary<string, (string Code, long RoleTypeId, string? NormalizedName)>? _roles;

    internal SeedBatch(NexoraDbContext context)
    {
        Context = context;
    }

    internal NexoraDbContext Context { get; }

    internal async Task StageMissingLookups<TEntity, TDefinition>(DbSet<TEntity> entities,
        IEnumerable<TDefinition> definitions, Func<TDefinition, string> getCode, Expression<Func<TEntity, string>> entityCode,
        Func<TDefinition, TEntity> create,
        CancellationToken cancellationToken) where TEntity : class
    {
        (TDefinition Definition, string Code)[] configured = definitions.Select(definition => (definition, getCode(definition))).ToArray();
        ValidateDefinitionCodes(configured.Select(entry => entry.Code), typeof(TEntity).Name);

        HashSet<string> codes;
        if (typeof(TEntity) == typeof(RoleType))
        {
            codes = (await ReadRoleTypes(cancellationToken)).Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        else
        {
            if (!_lookupCodes.TryGetValue(typeof(TEntity), out (HashSet<string> Codes, Func<string[]> ReadAddedCodes) lookup))
            {
                IQueryable<string> query = entities.AsNoTracking().Select(entityCode);
                lookup = ((await query.ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase),
                    () => Context.ChangeTracker.Entries<TEntity>().Where(entry => entry.State == EntityState.Added)
                        .Select(entry => entry.Property(entityCode).CurrentValue).ToArray());
                _lookupCodes.Add(typeof(TEntity), lookup);
            }

            codes = new HashSet<string>(lookup.Codes, StringComparer.OrdinalIgnoreCase);
            codes.UnionWith(lookup.ReadAddedCodes());
        }

        entities.AddRange(configured.Where(entry => !codes.Contains(entry.Code)).Select(entry => create(entry.Definition)));
    }

    internal static void ValidateDefinitionCodes(IEnumerable<string> codes, string catalogue)
    {
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (string code in codes)
        {
            if (string.IsNullOrWhiteSpace(code) || code.Length > SeedingConstants.MaxCodeLength
                || !string.Equals(code, code.Trim(), StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"{catalogue} seed codes must be nonempty, trimmed and no longer than {SeedingConstants.MaxCodeLength} characters.");
            }

            if (!seen.Add(code))
            {
                throw new InvalidOperationException($"{catalogue} seed definitions contain a duplicate code.");
            }
        }
    }

    internal async Task<IReadOnlyDictionary<string, (long? Id, RoleType? Tracked)>> ReadRoleTypes(CancellationToken cancellationToken)
    {
        IQueryable<RoleType> query = Context.RoleTypes.AsNoTracking();
        _roleTypes ??= await query.Select(type => new { type.Id, type.Code })
            .ToDictionaryAsync(type => type.Id, type => type.Code, cancellationToken);

        EntityEntry<RoleType>[] tracked = Context.ChangeTracker.Entries<RoleType>().ToArray();
        HashSet<long> trackedIds = tracked.Select(entry => entry.Property(type => type.Id).CurrentValue).ToHashSet();
        Dictionary<string, (long? Id, RoleType? Tracked)> types = new(StringComparer.OrdinalIgnoreCase);
        foreach ((long id, string code) in _roleTypes.Where(type => !trackedIds.Contains(type.Key)))
        {
            AddCode(types, code, (id, null), nameof(RoleType));
        }

        foreach (EntityEntry<RoleType> entry in tracked.Where(entry => entry.State != EntityState.Deleted))
        {
            PropertyEntry<RoleType, long> id = entry.Property(type => type.Id);
            AddCode(types, entry.Entity.Code, (id.IsTemporary ? null : id.CurrentValue, entry.Entity), nameof(RoleType));
        }

        return types;
    }

    internal async Task<IReadOnlyDictionary<string, (long RoleTypeId, string? NormalizedName, ApplicationRole? Tracked)>> ReadRoles(CancellationToken cancellationToken)
    {
        _roles ??= await Context.Roles.AsNoTracking()
            .Select(role => new { role.Id, role.Code, role.RoleTypeId, role.NormalizedName })
            .ToDictionaryAsync(role => role.Id, role => (role.Code, role.RoleTypeId, role.NormalizedName),
                StringComparer.OrdinalIgnoreCase, cancellationToken);

        EntityEntry<ApplicationRole>[] tracked = Context.ChangeTracker.Entries<ApplicationRole>().ToArray();
        HashSet<string> trackedIds = tracked.Select(entry => entry.Entity.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, (long RoleTypeId, string? NormalizedName, ApplicationRole? Tracked)> roles = new(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, (string Code, long RoleTypeId, string? NormalizedName)> role in _roles.Where(role => !trackedIds.Contains(role.Key)))
        {
            AddCode(roles, role.Value.Code, (role.Value.RoleTypeId, role.Value.NormalizedName, null), nameof(ApplicationRole));
        }

        foreach (EntityEntry<ApplicationRole> entry in tracked.Where(entry => entry.State != EntityState.Deleted))
        {
            ApplicationRole role = entry.Entity;
            AddCode(roles, role.Code, (entry.Property(value => value.RoleTypeId).CurrentValue, role.NormalizedName, role), nameof(ApplicationRole));
        }

        return roles;
    }

    private static void AddCode<T>(Dictionary<string, T> entries, string code, T value, string catalogue)
    {
        if (!entries.TryAdd(code, value))
        {
            throw new InvalidOperationException($"Conflicting {catalogue} records use the lookup code '{code}'.");
        }
    }

    internal async Task SaveChangesAsync(CancellationToken cancellationToken, bool refreshSnapshots = true)
    {
        RoleType[] addedRoleTypes = refreshSnapshots && _roleTypes is not null
            ? Context.ChangeTracker.Entries<RoleType>().Where(entry => entry.State == EntityState.Added)
                .Select(entry => entry.Entity).ToArray() : [];
        ApplicationRole[] addedRoles = refreshSnapshots && _roles is not null
            ? Context.ChangeTracker.Entries<ApplicationRole>().Where(entry => entry.State == EntityState.Added)
                .Select(entry => entry.Entity).ToArray() : [];
        (HashSet<string> Codes, string[] Added)[] lookupWrites = refreshSnapshots
            ? _lookupCodes.Values.Select(lookup => (lookup.Codes, lookup.ReadAddedCodes())).ToArray() : [];

        // The context save completes both application and audit persistence.
        await Context.SaveChangesAsync(cancellationToken);

        foreach ((HashSet<string> codes, string[] added) in lookupWrites)
        {
            codes.UnionWith(added);
        }

        foreach (RoleType type in addedRoleTypes)
        {
            _roleTypes![type.Id] = type.Code;
        }

        foreach (ApplicationRole role in addedRoles)
        {
            _roles![role.Id] = (role.Code, role.RoleTypeId, role.NormalizedName);
        }
    }
}