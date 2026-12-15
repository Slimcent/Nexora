using Microsoft.AspNetCore.Http;
using Nexora.Models.Enums;

namespace Shared.Application.Infrastructures.Authorization
{
    public static class SharedEndpointRegistry
    {
        public static bool IsSharedEndpoint(HttpContext httpContext)
        {
            AuthorizationScopeAttribute? scopeAttribute =
                httpContext.GetEndpoint()?
                    .Metadata
                    .GetMetadata<AuthorizationScopeAttribute>();

            return scopeAttribute?.Scope == AuthorizationScope.Both;
        }
    }
}