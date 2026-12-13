using System.Security.Cryptography;
using System.Text;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Entities.Identity;
using Shared.Application.Caching.Tags;

namespace Shared.Application.Caching.Keys;

public static class RoleCacheKeys
{
    public static string GetRole(string roleId) => $"{CacheTags.Roles}:id:{roleId}";

    public static string GetRoles(RoleRequest request)
    {
        string order = string.IsNullOrWhiteSpace(request.OrderBy) ? nameof(ApplicationRole.Name) : request.OrderBy.Trim();
        string status = request.Active switch { true => "active", false => "inactive", null => "all" };
        string type = request.RoleTypeId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
        string search = request.SearchTerm?.Trim().Normalize().ToUpperInvariant() ?? string.Empty;
        string searchHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(search)));

        return FormattableString.Invariant(
            $"{CacheTags.Roles}:list:page:{request.PageNumber}:size:{request.PageSize}:order:{order.ToUpperInvariant()}:status:{status}:type:{type}:search:{searchHash}");
    }
}