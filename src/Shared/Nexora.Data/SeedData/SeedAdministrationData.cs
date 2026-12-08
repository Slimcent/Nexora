using Microsoft.EntityFrameworkCore;
using Nexora.Data.Context;
using Nexora.Models.Configurations;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Data.SeedData;

internal static class SeedAdministrationData
{
    internal static async Task SeedRoleClaims(SeedBatch batch, Seed seed, CancellationToken cancellationToken)
    {
        NexoraDbContext context = batch.Context;
        ApplicationRole role = context.Roles.Local.SingleOrDefault(role => role.Code == SeedingConstants.Roles.SuperAdminCode)
            ?? await context.Roles.SingleAsync(role => role.Code == SeedingConstants.Roles.SuperAdminCode, cancellationToken);
        (long? id, RoleType? tracked) = (await batch.ReadRoleTypes(cancellationToken))[SeedingConstants.RoleTypes.PlatformCode];
        bool platformRole = role.RoleType?.Code == SeedingConstants.RoleTypes.PlatformCode || role.RoleTypeId == id;
        if (!platformRole || !role.Active || !role.IsSystemDefined)
        {
            throw new InvalidOperationException("The Super Admin role must be an active system-defined platform role.");
        }

        string[] codes = SeedingConstants.Administration.PermissionCodes.ToArray();
        List<Permission> permissions = await context.Permissions.AsNoTracking().Where(permission => codes.Contains(permission.Code))
            .ToListAsync(cancellationToken);
        if (permissions.Any(permission => permission.RoleTypeId != id))
        {
            throw new InvalidOperationException("An administration permission belongs to a different role type.");
        }

        HashSet<string> existingPermissions = permissions.Select(permission => permission.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        HashSet<string> existingClaims = (await context.RoleClaims.AsNoTracking()
            .Where(claim => claim.RoleId == role.Id && claim.ClaimType == SeedingConstants.Administration.ClaimType)
            .Select(claim => claim.ClaimValue!).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        foreach (string code in codes)
        {
            if (!existingPermissions.Contains(code))
            {
                Permission permission = new() { Code = code, Name = code };
                if (tracked is not null)
                {
                    permission.RoleType = tracked;
                }
                else
                {
                    permission.RoleTypeId = id!.Value;
                }

                context.Permissions.Add(permission);
            }

            if (!existingClaims.Contains(code))
            {
                context.RoleClaims.Add(new ApplicationRoleClaim
                {
                    Role = role, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = code
                });
            }
        }
    }

    internal static async Task SeedMenu(SeedBatch batch, Seed seed, CancellationToken cancellationToken)
    {
        NexoraDbContext context = batch.Context;
        (long? id, RoleType? tracked) = (await batch.ReadRoleTypes(cancellationToken))[SeedingConstants.RoleTypes.PlatformCode];
        Menu? menu = id is long roleTypeId
            ? await context.Menus.SingleOrDefaultAsync(menu => menu.RoleTypeId == roleTypeId && menu.ParentMenuId == null
                && menu.Name == SeedingConstants.Administration.MenuName, cancellationToken)
            : null;
        if (menu is null)
        {
            menu = new Menu { Name = SeedingConstants.Administration.MenuName };
            if (tracked is not null)
            {
                menu.RoleType = tracked;
            }
            else
            {
                menu.RoleTypeId = id!.Value;
            }

            context.Menus.Add(menu);
        }

        string[] codes = SeedingConstants.Administration.PermissionCodes.ToArray();
        Dictionary<string, Permission> permissions = await context.Permissions.AsNoTracking()
            .Where(permission => codes.Contains(permission.Code))
            .ToDictionaryAsync(permission => permission.Code, StringComparer.OrdinalIgnoreCase, cancellationToken);
        foreach (Permission permission in context.Permissions.Local)
        {
            permissions[permission.Code] = permission;
        }

        HashSet<string> existingLinks = (await context.MenuClaims.AsNoTracking().Where(link => link.MenuId == menu.Id)
            .Select(link => link.PermissionId).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        foreach (string code in codes)
        {
            Permission permission = permissions[code];
            if (permission.RoleType?.Code != SeedingConstants.RoleTypes.PlatformCode && permission.RoleTypeId != id)
            {
                throw new InvalidOperationException("An administration menu permission belongs to a different role type.");
            }

            if (!existingLinks.Contains(permission.Id))
            {
                MenuClaim link = new() { Menu = menu, PermissionId = permission.Id };
                context.MenuClaims.Add(link);
            }
        }
    }
}