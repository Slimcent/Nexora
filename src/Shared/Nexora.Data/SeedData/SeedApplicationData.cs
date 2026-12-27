using Nexora.Data.Extensions;
using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nexora.Data.Context;
using Nexora.Models.Configurations;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Shared;
using Nexora.Models.Extensions;

namespace Nexora.Data.SeedData;

public static class SeedApplicationData
{
    internal static IReadOnlyList<SeedOperation> Operations { get; } = Array.AsReadOnly<SeedOperation>(
    [
        new(SeedingConstants.Operations.AuditOutcomeV1, SeedAuditData.SeedAuditOutcomes),
        new(SeedingConstants.Operations.UserTypeV1, SeedUserTypeData.SeedUserTypes),
        new(SeedingConstants.Operations.RoleTypeV1, SeedRoleTypeData.SeedRoleTypes),
        new(SeedingConstants.Operations.QrCodeTypeV1, SeedQrCodeTypeData.SeedQrCodeTypes),
        new(SeedingConstants.Operations.PlanV1, SeedPlanData.SeedPlans, SeedingConstants.Operations.AuditOutcomeV1),
        new(SeedingConstants.Operations.PlanEntitlementV1, SeedPlanData.SeedFreePlanEntitlement, SeedingConstants.Operations.PlanV1),
        new(SeedingConstants.Operations.SubscriptionStatusV1, SeedSubscriptionStatusData.SeedSubscriptionStatuses),
        new(SeedingConstants.Operations.InvoiceStatusV1, SeedInvoiceStatusData.SeedInvoiceStatuses),
        new(SeedingConstants.Operations.PaymentStatusV1, SeedPaymentStatusData.SeedPaymentStatuses),
        new(SeedingConstants.Operations.GenderV1, SeedGenderData.SeedGenders),
        new(SeedingConstants.Operations.RoleV1, SeedRoleData.SeedRoles,
            SeedingConstants.Operations.RoleTypeV1, SeedingConstants.Operations.AuditOutcomeV1),
        new(SeedingConstants.Operations.RoleClaimsV1, SeedAdministrationData.SeedRoleClaims, SeedingConstants.Operations.RoleV1),
        new(SeedingConstants.Operations.MenuV1, SeedAdministrationData.SeedMenu, SeedingConstants.Operations.RoleClaimsV1),
        new(SeedingConstants.Operations.RoleV2, SeedRoleData.StandardiseSystemRoleNames,
            SeedingConstants.Operations.RoleV1),
        new(SeedingConstants.Operations.InformationUpdatePermissionsV1, SeedAdministrationData.SeedInformationUpdatePermissions,
            SeedingConstants.Operations.RoleClaimsV1),
        new(SeedingConstants.Operations.StatusTogglePermissionsV1, SeedAdministrationData.SeedStatusTogglePermissions,
            SeedingConstants.Operations.RoleClaimsV1),
        new(SeedingConstants.Operations.InformationReadPermissionsV1, SeedAdministrationData.SeedInformationReadPermissions,
            SeedingConstants.Operations.InformationUpdatePermissionsV1),
        new(SeedingConstants.Operations.AuditReadPermissionV1, SeedAdministrationData.SeedAuditReadPermission,
            SeedingConstants.Operations.RoleClaimsV1),
        new(SeedingConstants.Operations.OrganisationReadPermissionV1, SeedAdministrationData.SeedOrganisationReadPermission,
            SeedingConstants.Operations.RoleClaimsV1),
        new(SeedingConstants.Operations.ScopedIdentityRoleClaimsV1, SeedAdministrationData.SeedScopedIdentityRoleClaims,
            SeedingConstants.Operations.RoleClaimsV1),
        new(SeedingConstants.Operations.ScopedMenuClaimsV1, SeedAdministrationData.SeedScopedMenuClaims,
            SeedingConstants.Operations.MenuV1, SeedingConstants.Operations.ScopedIdentityRoleClaimsV1),
        new(SeedingConstants.Operations.OrganisationMembershipPermissionsV1, SeedAdministrationData.SeedOrganisationMembershipPermissions,
            SeedingConstants.Operations.ScopedMenuClaimsV1),
        new(SeedingConstants.Operations.StaffAndUserManagementPermissionsV1, SeedAdministrationData.SeedStaffAndUserManagementPermissions,
            SeedingConstants.Operations.OrganisationMembershipPermissionsV1),
        new(SeedingConstants.Operations.InvitationStatusV1, SeedInvitationStatusData.SeedInvitationStatuses),
        new(SeedingConstants.Operations.OrganisationInvitationPermissionsV1, SeedAdministrationData.SeedOrganisationInvitationPermissions,
            SeedingConstants.Operations.ScopedMenuClaimsV1)
    ]);

    public static Task EnsurePopulated(NexoraDbContext context, Seed? definitions = null, CancellationToken cancellationToken = default) =>
        EnsurePopulated(context, definitions ?? Seed.Foundation, Operations, cancellationToken);

    internal static async Task EnsurePopulated(NexoraDbContext context, Seed definitions, IReadOnlyList<SeedOperation> operations, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is not null || context.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException("Foundation seeding requires a context without pending changes or an active transaction.");
        }

        Seed seed = definitions.Validate();
        ValidateOperations(operations);

        IExecutionStrategy strategy = context.Database.CreateExecutionStrategy();
        HashSet<(string Code, int Version)> completed = await strategy.ExecuteAsync(
            token => ReadHistory(context, token), cancellationToken);
        if (operations.All(operation => completed.Contains(operation.Key)))
        {
            return;
        }

        (string Code, int Version)[] committing = [];
        try
        {
            await strategy.ExecuteAsync(context, async (_, token) =>
            {
                committing = [];
                context.ChangeTracker.Clear();
                context.InvalidateAuditOriginalValues();
                await using IDbContextTransaction transaction =
                    await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
                if (context.Database.IsSqlServer())
                {
                    await AcquireSeedLock(context, token);
                }

                HashSet<(string Code, int Version)> authoritativeHistory = await ReadHistory(context, token);
                SeedOperation[] pending = operations.Where(operation => !authoritativeHistory.Contains(operation.Key)).ToArray();
                SeedBatch batch = new(context);
                foreach (SeedOperation operation in pending)
                {
                    await operation.Execute(batch, seed, token);
                }

                if (pending.Length > 0)
                {
                    DateTime completedAt = DateTime.UtcNow;
                    context.SeedHistory.AddRange(pending.Select(operation => new SeedHistory
                    {
                        Code = operation.Key.Code,
                        Version = operation.Key.Version,
                        CompletedAt = completedAt
                    }));
                    await batch.SaveChangesAsync(token, refreshSnapshots: false);
                }

                committing = pending.Select(operation => operation.Key).ToArray();
                await transaction.CommitAsync(token);
                return true;
            }, async (_, token) =>
            {
                if (committing.Length == 0)
                {
                    return new ExecutionResult<bool>(false, false);
                }

                // The attempt's transaction has been disposed before commit verification runs.
                context.ChangeTracker.Clear();
                context.InvalidateAuditOriginalValues();
                HashSet<(string Code, int Version)> history = await ReadHistory(context, token);
                return new ExecutionResult<bool>(committing.All(history.Contains), true);
            }, cancellationToken);
        }
        catch
        {
            context.ChangeTracker.Clear();
            context.InvalidateAuditOriginalValues();
            throw;
        }
    }

    private static Task<HashSet<(string Code, int Version)>> ReadHistory(NexoraDbContext context, CancellationToken cancellationToken) =>
        context.SeedHistory.AsNoTracking().Select(entry => new ValueTuple<string, int>(entry.Code, entry.Version))
            .ToHashSetAsync(cancellationToken);

    private static void ValidateOperations(IReadOnlyList<SeedOperation> operations)
    {
        HashSet<(string Code, int Version)> seen = new();
        foreach (SeedOperation operation in operations)
        {
            (string code, int version) = operation.Key;
            if (string.IsNullOrEmpty(code) || code.Length > SeedingConstants.MaxCodeLength
                || code.Any(character => !char.IsAsciiLetterUpper(character) && !char.IsAsciiDigit(character) && character != '_')
                || version < 1)
            {
                throw new InvalidOperationException("Seed operations require an uppercase code and a positive version.");
            }

            if (seen.Contains(operation.Key))
            {
                throw new InvalidOperationException($"Duplicate seed operation {code} version {version}.");
            }

            if (operation.Dependencies.Count != operation.Dependencies.Distinct().Count())
            {
                throw new InvalidOperationException($"Seed operation {code} version {version} declares duplicate dependencies.");
            }

            if (operation.Dependencies.Any(dependency => !seen.Contains(dependency))
                || (version > 1 && !seen.Contains((code, version - 1))))
            {
                throw new InvalidOperationException($"Seed operation {code} version {version} has a missing or out-of-order dependency.");
            }

            seen.Add(operation.Key);
        }
    }

    internal static Task AcquireSeedLock(NexoraDbContext context, CancellationToken cancellationToken) =>
        context.AcquireApplicationLockAsync(SeedingConstants.Operations.LockResource, cancellationToken);
}