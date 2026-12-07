using Microsoft.AspNetCore.Http;
using Nexora.Data.Interfaces;
using Nexora.Models.Extensions;

namespace Nexora.Data.Infrastructure.Tracking;

internal sealed class HttpCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _accessor;

    public HttpCurrentUser(IHttpContextAccessor accessor)
    {
        _accessor = accessor;
    }

    public string? UserId => _accessor.HttpContext?.User.GetUserId();
    public string? Username => _accessor.HttpContext?.User.GetUsername();
    public bool IsAuthenticated => _accessor.HttpContext?.User.Identities.Any(identity => identity.IsAuthenticated) == true;
}
