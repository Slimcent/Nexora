using Nexora.Models.Enums;

namespace Shared.Application.Infrastructures.Authorization
{
    public sealed record AuthorizationOperationScope(AuthorizationScope Scope, string? OrganisationId);
}
