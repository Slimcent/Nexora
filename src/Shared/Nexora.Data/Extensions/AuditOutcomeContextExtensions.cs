using Microsoft.EntityFrameworkCore;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Auditing;

namespace Nexora.Data.Extensions;

internal static class AuditOutcomeContextExtensions
{
    internal static int GetSuccessAuditOutcomeId(this DbSet<AuditOutcome> outcomes) =>
        SuccessOutcomeId(outcomes).Single();

    internal static Task<int> GetSuccessAuditOutcomeIdAsync(this DbSet<AuditOutcome> outcomes, CancellationToken cancellationToken) =>
        SuccessOutcomeId(outcomes).SingleAsync(cancellationToken);

    private static IQueryable<int> SuccessOutcomeId(DbSet<AuditOutcome> outcomes) =>
        outcomes.AsNoTracking().Where(outcome => outcome.Code == SeedingConstants.AuditOutcomes.SuccessCode).Select(outcome => outcome.Id);
}