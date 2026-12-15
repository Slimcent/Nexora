namespace Nexora.Models.Constants;

/// <summary>
/// Defines permission codes corresponding to registered API endpoints.
/// </summary>
public static class PermissionConstants
{
    /// <summary>
    /// Defines permissions for Platform administration operations.
    /// </summary>
    public static class Platform
    {
        public const string CreateRole = "create-role";
        public const string CreateRoles = "create-roles";
        public const string UpdateRole = "update-role";
        public const string UpdateRoles = "update-roles";
        public const string DeleteRole = "delete-role";
        public const string DeleteRoles = "delete-roles";
        public const string ToggleRole = "toggle-role";
        public const string ToggleRoles = "toggle-roles";
        public const string AllRoles = "all-roles";
        public const string GetRolesPage = "get-roles-page";
        public const string GetRoleClaims = "get-role-claims";
        public const string UpdateRoleClaims = "update-role-claims";
        public const string GetAllClaims = "get-all-claims";
        public const string GetAllPermissions = "get-all-permissions";
        public const string GetRouteNames = "get-route-names";
        public const string AddMenu = "create-menu";
        public const string UpdateMenu = "update-menu";
        public const string ActivationToggleMenu = "activation-toggle-menu";
        public const string GetMenu = "get-menu";
        public const string DeleteMenu = "delete-menu";
        public const string AddMenuClaim = "add-claims-to-menu";
        public const string DeleteMenuClaim = "delete-menu-claim";
        public const string ActivationToggleMenuClaim = "activation-toggle-menu-claim";
        public const string GetPagedMenuClaims = "get-paged-menu-claims";
        public const string GetMenuClaims = "get-menu-claims";
        public const string GetAllMenus = "get-all-menus";
        public const string GetMenusWithClaims = "get-menus-with-claims";
    }

    /// <summary>
    /// Defines permissions for Organisation operations when dedicated endpoints are registered.
    /// </summary>
    public static class Organisation
    {
    }
}