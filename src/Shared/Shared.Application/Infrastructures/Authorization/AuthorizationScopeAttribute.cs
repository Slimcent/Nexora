using Nexora.Models.Enums;
using Shared.Application.Interfaces;

namespace Shared.Application.Infrastructures.Authorization;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AuthorizationScopeAttribute : Attribute
{
    public AuthorizationScope Scope { get; }

    public Type? ResolverType { get; }

    public AuthorizationScopeAttribute(AuthorizationScope scope, Type? resolverType = null)
    {
        if (resolverType is not null && !typeof(IAuthorizationScopeResolver).IsAssignableFrom(resolverType))
        {
            throw new ArgumentException("The resolver must implement IAuthorizationScopeResolver.", nameof(resolverType));
        }

        if (scope != AuthorizationScope.Both && resolverType is not null)
        {
            throw new ArgumentException("A custom scope resolver can only be used with AuthorizationScope.Both.",
                nameof(resolverType));
        }

        Scope = scope;
        ResolverType = resolverType;
    }
}