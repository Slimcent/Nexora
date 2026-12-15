using Microsoft.AspNetCore.Http;
using Shared.Application.Infrastructures.Authorization;

namespace Shared.Application.Interfaces
{
    public interface IAuthorizationScopeResolver
    {
        Task<AuthorizationOperationScope?> ResolveAsync(HttpContext httpContext, CancellationToken cancellationToken);
    }
}
