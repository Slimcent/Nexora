using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Nexora.Models.Entities.Identity;

namespace Nexora.IntegrationTests.Data.Context;

internal sealed class AuthenticatedTestRequest : IHttpContextAccessor
{
    public AuthenticatedTestRequest(ApplicationUser caller)
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, caller.Id)], "Test"))
        };
    }

    public HttpContext? HttpContext { get; set; }
}