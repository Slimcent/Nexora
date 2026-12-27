using Microsoft.EntityFrameworkCore;
using Nexora.Data.Context;
using Nexora.Models.Configurations;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.Menus;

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
        HashSet<string> existingClaims = (await context.RoleClaims.AsNoTracking()
            .Where(claim => claim.RoleId == role.Id && claim.ClaimType == SeedingConstants.Administration.ClaimType)
            .Select(claim => claim.ClaimValue!).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        foreach (string code in codes)
        {
            if (!existingClaims.Contains(code))
            {
                context.RoleClaims.Add(new ApplicationRoleClaim
                {
                    Role = role, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = code, Active = true
                });
            }
        }
    }

    internal static Task SeedInformationUpdatePermissions(SeedBatch batch, Seed seed, CancellationToken cancellationToken) =>
        SeedPermissionsWithPlatformGrants(batch,
        [
            ("update-staff", SeedingConstants.RoleTypes.PlatformCode),
            ("update-organisation", SeedingConstants.RoleTypes.OrganisationCode)
        ], cancellationToken);

    internal static Task SeedStatusTogglePermissions(SeedBatch batch, Seed seed, CancellationToken cancellationToken) =>
        SeedPermissionsWithPlatformGrants(batch,
        [
            ("toggle-staff-status", SeedingConstants.RoleTypes.PlatformCode),
            ("toggle-organisation-status", SeedingConstants.RoleTypes.PlatformCode)
        ], cancellationToken);

    internal static Task SeedInformationReadPermissions(SeedBatch batch, Seed seed, CancellationToken cancellationToken) =>
        SeedPermissionsWithPlatformGrants(batch, [("get-staff", SeedingConstants.RoleTypes.PlatformCode)], cancellationToken);

    internal static Task SeedAuditReadPermission(SeedBatch batch, Seed seed, CancellationToken cancellationToken) =>
        SeedPermissionsWithPlatformGrants(batch, [("get-audit-trails", SeedingConstants.RoleTypes.PlatformCode)], cancellationToken);

    internal static Task SeedOrganisationReadPermission(SeedBatch batch, Seed seed, CancellationToken cancellationToken) =>
        SeedPermissionsWithPlatformGrants(batch, [("get-organisation", SeedingConstants.RoleTypes.OrganisationCode)],
            cancellationToken, "get-organisation");

    internal static async Task SeedScopedIdentityRoleClaims(SeedBatch batch, Seed seed, CancellationToken cancellationToken)
    {
        await SeedPermissionsWithPlatformGrants(batch,
            [("create-staff", AppConstants.RoleTypes.PlatformCode), ("get-user-organisations", AppConstants.RoleTypes.PlatformCode)],
            cancellationToken);

        NexoraDbContext context = batch.Context;
        (long? roleTypeId, RoleType? trackedType) = (await batch.ReadRoleTypes(cancellationToken))[AppConstants.RoleTypes.OrganisationCode];
        foreach (string roleCode in new[] { AppConstants.Roles.OwnerCode, AppConstants.Roles.AdminCode, AppConstants.Roles.MemberCode })
        {
            ApplicationRole role = context.Roles.Local.SingleOrDefault(x => x.Code == roleCode)
                ?? await context.Roles.SingleAsync(x => x.Code == roleCode, cancellationToken);
            if (!role.IsSystemDefined || (role.RoleTypeId != roleTypeId && (trackedType is null || !ReferenceEquals(role.RoleType, trackedType))))
            {
                throw new InvalidOperationException("Organisation claims require an existing system-defined Organisation role.");
            }

            List<string> claims = ["select-organisation", "get-organisation"];
            if (roleCode != AppConstants.Roles.MemberCode)
            {
                claims.Add("update-organisation");
            }

            List<string?> existing = await context.RoleClaims.AsNoTracking().Where(x => x.RoleId == role.Id
                && x.ClaimType == AppConstants.Administration.ClaimType && claims.Contains(x.ClaimValue!))
                .Select(x => x.ClaimValue).ToListAsync(cancellationToken);
            foreach (string claim in claims.Where(x => !existing.Contains(x, StringComparer.OrdinalIgnoreCase)))
            {
                context.RoleClaims.Add(new ApplicationRoleClaim
                {
                    Role = role, ClaimType = AppConstants.Administration.ClaimType, ClaimValue = claim, Active = true
                });
            }
        }
    }

    private static async Task SeedPermissionsWithPlatformGrants(SeedBatch batch, (string Permission, string RoleType)[] definitions, CancellationToken cancellationToken, string? sharedPlatformGrant = null)
    {
        NexoraDbContext context = batch.Context;
        IReadOnlyDictionary<string, (long? Id, RoleType? Tracked)> roleTypes = await batch.ReadRoleTypes(cancellationToken);
        ApplicationRole superAdmin = context.Roles.Local.SingleOrDefault(x => x.Code == SeedingConstants.Roles.SuperAdminCode)
            ?? await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.SuperAdminCode, cancellationToken);
        (long? platformId, RoleType? platformType) = roleTypes[SeedingConstants.RoleTypes.PlatformCode];
        if (!superAdmin.IsSystemDefined || (superAdmin.RoleTypeId != platformId && (platformType is null || !ReferenceEquals(superAdmin.RoleType, platformType))))
        {
            throw new InvalidOperationException("Management permission grants require the system-defined Platform Super Admin role.");
        }

        string[] platformCodes = definitions.Where(x => x.RoleType == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Permission).Concat(sharedPlatformGrant is null ? [] : [sharedPlatformGrant]).ToArray();
        List<string?> existingGrants = await context.RoleClaims.AsNoTracking().Where(x => x.RoleId == superAdmin.Id
            && x.ClaimType == SeedingConstants.Administration.ClaimType && platformCodes.Contains(x.ClaimValue!))
            .Select(x => x.ClaimValue).ToListAsync(cancellationToken);
        foreach (string code in platformCodes.Where(x => !existingGrants.Contains(x, StringComparer.OrdinalIgnoreCase)))
        {
            context.RoleClaims.Add(new ApplicationRoleClaim
            {
                Role = superAdmin, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = code, Active = true
            });
        }
    }

    internal static Task SeedMenu(SeedBatch batch, Seed seed, CancellationToken cancellationToken) =>
        SeedMenuClaims(batch, SeedingConstants.RoleTypes.PlatformCode, SeedingConstants.Administration.PermissionCodes, cancellationToken);

    internal static async Task SeedScopedMenuClaims(SeedBatch batch, Seed seed, CancellationToken cancellationToken)
    {
        await SeedMenuClaims(batch, SeedingConstants.RoleTypes.PlatformCode,
            ["create-staff", "update-staff", "toggle-staff-status", "get-staff", "get-audit-trails", "toggle-organisation-status",
                "get-organisation", "get-user-organisations"], cancellationToken);
        await SeedMenuClaims(batch, SeedingConstants.RoleTypes.OrganisationCode,
            ["get-organisation", "update-organisation", "select-organisation"], cancellationToken);
    }

    internal static async Task SeedOrganisationMembershipPermissions(SeedBatch batch, Seed seed, CancellationToken cancellationToken)
    {
        string[] management = ["get-organisation-members", "get-organisation-member", "toggle-organisation-member-status"];
        string[] platform = ["get-organisations", "get-organisation-statistics", .. management];
        await SeedPermissionsWithPlatformGrants(batch, platform.Select(x => (x, SeedingConstants.RoleTypes.PlatformCode)).ToArray(), cancellationToken);
        await SeedMenuClaims(batch, SeedingConstants.RoleTypes.PlatformCode, platform, cancellationToken);
        await SeedMenuClaims(batch, SeedingConstants.RoleTypes.OrganisationCode, ["leave-organisation", .. management], cancellationToken);

        NexoraDbContext context = batch.Context;
        (long? roleTypeId, RoleType? trackedType) = (await batch.ReadRoleTypes(cancellationToken))[SeedingConstants.RoleTypes.OrganisationCode];
        foreach (string roleCode in new[] { SeedingConstants.Roles.OwnerCode, SeedingConstants.Roles.AdminCode, SeedingConstants.Roles.MemberCode })
        {
            ApplicationRole role = context.Roles.Local.SingleOrDefault(x => x.Code == roleCode)
                ?? await context.Roles.SingleAsync(x => x.Code == roleCode, cancellationToken);
            if (!role.IsSystemDefined || (role.RoleTypeId != roleTypeId && (trackedType is null || !ReferenceEquals(role.RoleType, trackedType))))
            {
                throw new InvalidOperationException("Organisation claims require an existing system-defined Organisation role.");
            }

            string[] claims = roleCode == SeedingConstants.Roles.MemberCode ? ["leave-organisation"] : ["leave-organisation", .. management];
            List<string?> existing = await context.RoleClaims.AsNoTracking().Where(x => x.RoleId == role.Id
                && x.ClaimType == SeedingConstants.Administration.ClaimType && claims.Contains(x.ClaimValue!))
                .Select(x => x.ClaimValue).ToListAsync(cancellationToken);
            foreach (string claim in claims.Where(x => !existing.Contains(x, StringComparer.OrdinalIgnoreCase)))
            {
                context.RoleClaims.Add(new ApplicationRoleClaim
                {
                    Role = role, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = claim, Active = true
                });
            }
        }
    }

    internal static async Task SeedStaffAndUserManagementPermissions(SeedBatch batch, Seed seed, CancellationToken cancellationToken)
    {
        string[] claims = ["create-staffs", "get-staffs", "get-staff-statistics", "get-users", "get-user", "get-user-statistics", "toggle-user-status", "toggle-users-status", "unlock-user", "unlock-users"];
        await SeedPermissionsWithPlatformGrants(batch, claims.Select(x => (x, SeedingConstants.RoleTypes.PlatformCode)).ToArray(), cancellationToken);
        await SeedMenuClaims(batch, SeedingConstants.RoleTypes.PlatformCode, claims, cancellationToken);
    }

    internal static async Task SeedOrganisationInvitationPermissions(SeedBatch batch, Seed seed, CancellationToken cancellationToken)
    {
        string[] claims =
        [
            AppConstants.InvitationEndpoints.CreateInvitation, AppConstants.InvitationEndpoints.CreateInvitations,
            AppConstants.InvitationEndpoints.GetInvitation, AppConstants.InvitationEndpoints.GetInvitations,
            AppConstants.InvitationEndpoints.RevokeInvitation, AppConstants.InvitationEndpoints.ResendInvitation,
            AppConstants.InvitationEndpoints.GetInvitationStatistics
        ];
        string[] platform = [.. claims, AppConstants.InvitationEndpoints.GetUserInvitations, AppConstants.InvitationEndpoints.GetOrganisationInvitations];
        await SeedPermissionsWithPlatformGrants(batch, platform.Select(x => (x, SeedingConstants.RoleTypes.PlatformCode)).ToArray(), cancellationToken);
        await SeedMenuClaims(batch, SeedingConstants.RoleTypes.PlatformCode, platform, cancellationToken);
        await SeedMenuClaims(batch, SeedingConstants.RoleTypes.OrganisationCode, claims, cancellationToken);

        NexoraDbContext context = batch.Context;
        (long? roleTypeId, RoleType? trackedType) = (await batch.ReadRoleTypes(cancellationToken))[SeedingConstants.RoleTypes.OrganisationCode];
        foreach (string roleCode in new[] { SeedingConstants.Roles.OwnerCode, SeedingConstants.Roles.AdminCode })
        {
            ApplicationRole role = context.Roles.Local.SingleOrDefault(x => x.Code == roleCode)
                ?? await context.Roles.SingleAsync(x => x.Code == roleCode, cancellationToken);
            if (!role.IsSystemDefined || (role.RoleTypeId != roleTypeId && (trackedType is null || !ReferenceEquals(role.RoleType, trackedType))))
            {
                throw new InvalidOperationException("Organisation claims require an existing system-defined Organisation role.");
            }

            List<string?> existing = await context.RoleClaims.AsNoTracking().Where(x => x.RoleId == role.Id
                && x.ClaimType == SeedingConstants.Administration.ClaimType && claims.Contains(x.ClaimValue!))
                .Select(x => x.ClaimValue).ToListAsync(cancellationToken);
            foreach (string claim in claims.Where(x => !existing.Contains(x, StringComparer.OrdinalIgnoreCase)))
            {
                context.RoleClaims.Add(new ApplicationRoleClaim
                {
                    Role = role, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = claim, Active = true
                });
            }
        }
    }

    private static async Task SeedMenuClaims(SeedBatch batch, string roleTypeCode, IEnumerable<string> codes, CancellationToken cancellationToken)
    {
        NexoraDbContext context = batch.Context;
        (long? id, RoleType? tracked) = (await batch.ReadRoleTypes(cancellationToken))[roleTypeCode];
        Menu? menu = context.Menus.Local.SingleOrDefault(x => x.ParentMenuId == null && x.Name == SeedingConstants.Administration.MenuName)
            ?? await context.Menus.SingleOrDefaultAsync(x => x.ParentMenuId == null && x.Name == SeedingConstants.Administration.MenuName, cancellationToken);
        if (menu is null)
        {
            menu = new Menu { Name = SeedingConstants.Administration.MenuName };
            context.Menus.Add(menu);
        }

        HashSet<string> existingClaims = id is long roleTypeId
            ? (await context.MenuClaims.AsNoTracking().Where(x => x.MenuId == menu.Id && x.RoleTypeId == roleTypeId)
                .Select(x => x.ClaimValue).ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new(StringComparer.OrdinalIgnoreCase);
        foreach (MenuClaim staged in context.MenuClaims.Local.Where(x => x.MenuId == menu.Id
            && (id.HasValue && x.RoleTypeId == id || tracked is not null && ReferenceEquals(x.RoleType, tracked))))
        {
            existingClaims.Add(staged.ClaimValue);
        }

        foreach (string code in codes)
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