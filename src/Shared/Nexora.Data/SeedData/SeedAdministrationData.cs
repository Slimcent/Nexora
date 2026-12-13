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
        List<Permission> permissions = await context.Permissions.AsNoTracking().Where(permission => codes.Contains(permission.ClaimValue))
            .ToListAsync(cancellationToken);
        if (permissions.Any(permission => permission.RoleTypeId != id))
        {
            throw new InvalidOperationException("An administration permission belongs to a different role type.");
        }

        HashSet<string> existingPermissions = permissions.Select(permission => permission.ClaimValue).ToHashSet(StringComparer.OrdinalIgnoreCase);
        HashSet<string> existingClaims = (await context.RoleClaims.AsNoTracking()
            .Where(claim => claim.RoleId == role.Id && claim.ClaimType == SeedingConstants.Administration.ClaimType)
            .Select(claim => claim.ClaimValue!).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        foreach (string code in codes)
        {
            if (!existingPermissions.Contains(code))
            {
                Permission permission = new() { ClaimValue = code, Name = code };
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
                    Role = role, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = code, Active = true
                });
            }
        }
    }

    internal static async Task SeedMenu(SeedBatch batch, Seed seed, CancellationToken cancellationToken)
    {
        NexoraDbContext context = batch.Context;
        (long? id, RoleType? tracked) = (await batch.ReadRoleTypes(cancellationToken))[SeedingConstants.RoleTypes.PlatformCode];
        Menu? menu = await context.Menus.SingleOrDefaultAsync(x => x.ParentMenuId == null && x.Name == SeedingConstants.Administration.MenuName, cancellationToken);
        if (menu is null)
        {
            menu = new Menu { Name = SeedingConstants.Administration.MenuName };
            context.Menus.Add(menu);
        }

        HashSet<string> existingClaims = id is long roleTypeId
            ? (await context.MenuClaims.AsNoTracking().Where(x => x.MenuId == menu.Id && x.RoleTypeId == roleTypeId)
                .Select(x => x.ClaimValue).ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new(StringComparer.OrdinalIgnoreCase);
        foreach (string code in SeedingConstants.Administration.PermissionCodes)
        {
            if (existingClaims.Add(code))
            {
                MenuClaim claim = new() { Menu = menu, ClaimValue = code };
                if (tracked is not null)
                {
                    claim.RoleType = tracked;
                }
                else
                {
                    claim.RoleTypeId = id!.Value;
                }

                context.MenuClaims.Add(claim);
            }
        }
    }
}