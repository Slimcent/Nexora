using Nexora.Api.Documentation.Definitions.Keys;
using Nexora.Api.Documentation.Models;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Pagination;
using Nexora.Models.Results;

namespace Nexora.Api.Documentation.Definitions.EndpointDefinitions
{
    public static class RoleDocumentation
    {
        public static readonly IReadOnlyDictionary<string, ApiOperationDocumentation> Operations =
            new Dictionary<string, ApiOperationDocumentation>
            {
                [RoleDocumentationKeys.CreateRole] = new ApiOperationDocumentation
                {
                    Summary = "Create Role",
                    Description = "Creates a role with the supplied name, code and role type.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["201"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<RoleResponse>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                        ["403"] = CommonApiResponses.Forbidden("The operation would affect a protected or reserved role."),
                        ["409"] = CommonApiResponses.Conflict(),
                    }
                },

                [RoleDocumentationKeys.CreateRoles] = new ApiOperationDocumentation
                {
                    Summary = "Create Roles",
                    Description = "Creates valid roles and reports skipped entries.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["201"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<CreateRolesResponse>)
                        },
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "All entries were skipped.",
                            ResponseType = typeof(SuccessResponse<CreateRolesResponse>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                        ["409"] = CommonApiResponses.Conflict(),
                    }
                },

                [RoleDocumentationKeys.UpdateRole] = new ApiOperationDocumentation
                {
                    Summary = "Update Role",
                    Description = "Updates the selected role.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<RoleResponse>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                        ["403"] = CommonApiResponses.Forbidden("The operation would affect a protected or reserved role."),
                        ["404"] = CommonApiResponses.NotFound(),
                        ["409"] = CommonApiResponses.Conflict(),
                    }
                },

                [RoleDocumentationKeys.UpdateRoles] = new ApiOperationDocumentation
                {
                    Summary = "Update Roles",
                    Description = "Updates eligible roles and reports skipped entries.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<UpdateRolesResponse>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                        ["409"] = CommonApiResponses.Conflict(),
                    }
                },

                [RoleDocumentationKeys.DeleteRole] = new ApiOperationDocumentation
                {
                    Summary = "Delete Role",
                    Description = "Deletes the selected role if it has no protected dependencies.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<bool>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                        ["403"] = CommonApiResponses.Forbidden("The operation would affect a protected or reserved role."),
                        ["404"] = CommonApiResponses.NotFound(),
                        ["409"] = CommonApiResponses.Conflict(),
                    }
                },

                [RoleDocumentationKeys.DeleteRoles] = new ApiOperationDocumentation
                {
                    Summary = "Delete Roles",
                    Description = "Deletes eligible roles in one operation.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<DeleteRolesResponse>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                        ["409"] = CommonApiResponses.Conflict(),
                    }
                },

                [RoleDocumentationKeys.ToggleRole] = new ApiOperationDocumentation
                {
                    Summary = "Toggle Role",
                    Description = "Reverses the selected role's active state and returns the new state.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<bool>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                        ["403"] = CommonApiResponses.Forbidden("The operation would affect a protected or reserved role."),
                        ["404"] = CommonApiResponses.NotFound(),
                        ["409"] = CommonApiResponses.Conflict(),
                    }
                },

                [RoleDocumentationKeys.ToggleRoles] = new ApiOperationDocumentation
                {
                    Summary = "Toggle Roles",
                    Description = "Reverses the active state of eligible roles.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<ToggleRolesResponse>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                        ["409"] = CommonApiResponses.Conflict(),
                    }
                },

                [RoleDocumentationKeys.AddUserToRole] = new ApiOperationDocumentation
                {
                    Summary = "Add User To Role",
                    Description = "Assigns one user in the supplied role scope.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<bool>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                        ["404"] = CommonApiResponses.NotFound(),
                        ["409"] = CommonApiResponses.Conflict(),
                    }
                },

                [RoleDocumentationKeys.AddUsersToRole] = new ApiOperationDocumentation
                {
                    Summary = "Add Users To Role",
                    Description = "Assigns eligible users and reports skipped entries.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<AddUsersToRoleResponse>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                        ["404"] = CommonApiResponses.NotFound(),
                        ["409"] = CommonApiResponses.Conflict(),
                    }
                },

                [RoleDocumentationKeys.RemoveUserFromRole] = new ApiOperationDocumentation
                {
                    Summary = "Remove User From Role",
                    Description = "Replaces a user's existing role in the supplied scope.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<bool>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                        ["404"] = CommonApiResponses.NotFound(),
                        ["409"] = CommonApiResponses.Conflict(),
                    }
                },

                [RoleDocumentationKeys.RemoveUsersFromRole] = new ApiOperationDocumentation
                {
                    Summary = "Remove Users From Role",
                    Description = "Replaces an existing role for eligible users.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<RemoveUsersFromRoleResponse>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                        ["404"] = CommonApiResponses.NotFound(),
                        ["409"] = CommonApiResponses.Conflict(),
                    }
                },

                [RoleDocumentationKeys.GetRoleByUserId] = new ApiOperationDocumentation
                {
                    Summary = "Get Role By User Id",
                    Description = "Returns a user's single role in the requested scope.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<RoleResponse>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                        ["404"] = CommonApiResponses.NotFound(),
                        ["409"] = CommonApiResponses.Conflict(),
                    }
                },

                [RoleDocumentationKeys.GetUserRoles] = new ApiOperationDocumentation
                {
                    Summary = "Get User Roles",
                    Description = "Returns roles assigned to the specified user.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<List<RoleResponse>>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                        ["404"] = CommonApiResponses.NotFound(),
                    }
                },

                [RoleDocumentationKeys.GetRoles] = new ApiOperationDocumentation
                {
                    Summary = "Get Roles",
                    Description = "Returns the complete role catalogue.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<List<RoleResponse>>)
                        },
                    }
                },

                [RoleDocumentationKeys.GetRolesByCursor] = new ApiOperationDocumentation
                {
                    Summary = "Get Roles By Cursor",
                    Description = "Lists roles by name or code with search, status, role type and a continuation cursor.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<CursorPagedResponse<RoleResponse>>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                    }
                },
            };
    }
}