using Nexora.Caching.Configuration;
using Shared.Application.Caching.Tags;

namespace Shared.Application.Caching.Policies;

public static class CachePolicies
{
    public static readonly CacheEntryOptions Roles = new() { Tags = [CacheTags.Roles] };
}