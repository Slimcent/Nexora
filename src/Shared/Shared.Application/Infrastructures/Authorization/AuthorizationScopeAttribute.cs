using Nexora.Models.Enums;

namespace Shared.Application.Infrastructures.Authorization;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AuthorizationScopeAttribute : Attribute
{
    public AuthorizationScope Scope { get; }

    public AuthorizationScopeAttribute(AuthorizationScope scope)
    {
        Scope = scope;
    }
}