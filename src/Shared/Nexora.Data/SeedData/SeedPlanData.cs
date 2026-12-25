using Microsoft.EntityFrameworkCore;
using Nexora.Models.Configurations;
using Nexora.Models.Constants;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Data.SeedData;

internal static class SeedPlanData
{
    internal static Task SeedPlans(SeedBatch batch, Seed seed, CancellationToken cancellationToken) =>
        batch.StageMissingLookups(batch.Context.Plans,
            new[] { (Code: SeedingConstants.Plans.FreeCode, Name: SeedingConstants.Plans.FreeName) },
            x => x.Code, x => x.Code, x => new Plan { Code = x.Code, Name = x.Name }, cancellationToken);

    internal static async Task SeedFreePlanEntitlement(SeedBatch batch, Seed seed, CancellationToken cancellationToken)
    {
        Plan? stagedPlan = batch.Context.Plans.Local.SingleOrDefault(x => string.Equals(x.Code, SeedingConstants.Plans.FreeCode, StringComparison.OrdinalIgnoreCase));
        string? planId = stagedPlan?.Id ?? await batch.Context.Plans.Where(x => x.Code == SeedingConstants.Plans.FreeCode).Select(x => x.Id).SingleOrDefaultAsync(cancellationToken);
        if (planId is null)
        {
            throw new InvalidOperationException("The FREE plan must exist before its entitlement can be seeded.");
        }

        if (await batch.Context.PlanEntitlements.AnyAsync(x => x.PlanId == planId, cancellationToken))
        {
            return;
        }

        batch.Context.PlanEntitlements.Add(new PlanEntitlement
        {
            PlanId = planId,
            MaxStaticQrCodes = 5,
            MaxDynamicQrCodes = 2,
            AdvancedAnalyticsEnabled = false
        });
    }
}