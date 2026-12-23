using Nexora.Api.Documentation.Definitions.Keys;
using Nexora.Api.Documentation.Models;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Results;

namespace Nexora.Api.Documentation.Definitions.EndpointDefinitions
{
    public static class ClaimsDocumentation
    {
        public static readonly IReadOnlyDictionary<string, ApiOperationDocumentation> Operations =
            new Dictionary<string, ApiOperationDocumentation>
            {
                [ClaimsDocumentationKeys.GetRoleClaims] = new ApiOperationDocumentation
                {
                    Summary = "Get Role Claims",
                    Description = "Returns assigned claims grouped by menu for a role and optional organisation.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<List<MenuClaimsResponse>>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                        ["404"] = CommonApiResponses.NotFound(),
                    }
                },

                [ClaimsDocumentationKeys.UpdateRoleClaims] = new ApiOperationDocumentation
                {
                    Summary = "Update Role Claims",
                    Description = "Adds or reactivates selected role claims.",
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

                [ClaimsDocumentationKeys.BlacklistOrganisationClaims] = new ApiOperationDocumentation
                {
                    Summary = "Blacklist Organisation Claims",
                    Description = "Blacklists selected claims for an entire organisation or a specific role within the organisation without modifying assigned claims.",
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

                [ClaimsDocumentationKeys.RemoveOrganisationClaimsBlacklist] = new ApiOperationDocumentation
                {
                    Summary = "Remove Organisation Claims Blacklist",
                    Description = "Removes selected blacklist restrictions for an entire organisation or a specific role within the organisation without modifying assigned claims.",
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

                [ClaimsDocumentationKeys.GetUserClaims] = new ApiOperationDocumentation
                {
                    Summary = "Get User Claims",
                    Description = "Returns active direct claim values for the requested user and scope.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<List<string>>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                        ["404"] = CommonApiResponses.NotFound(),
                    }
                },

                [ClaimsDocumentationKeys.GetAllClaimsForUser] = new ApiOperationDocumentation
                {
                    Summary = "Get All Claims For User",
                    Description = "Returns menu-grouped user claims and blacklist status.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<List<AllUserMenuClaimsResponse>>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                        ["404"] = CommonApiResponses.NotFound(),
                    }
                },

                [ClaimsDocumentationKeys.ReplaceUserClaims] = new ApiOperationDocumentation
                {
                    Summary = "Replace User Claims",
                    Description = "Replaces direct grants and reconciles the user's blacklist.",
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

                [ClaimsDocumentationKeys.AddUserClaims] = new ApiOperationDocumentation
                {
                    Summary = "Add User Claims",
                    Description = "Updates direct grants and reconciles the user's blacklist using the same operation as Replace User Claims.",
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

                [ClaimsDocumentationKeys.GetAllClaims] = new ApiOperationDocumentation
                {
                    Summary = "Get All Claims",
                    Description = "Returns the active menu claim catalogue.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<List<MenuClaimsResponse>>)
                        },
                    }
                },

                [ClaimsDocumentationKeys.GetRouteNames] = new ApiOperationDocumentation
                {
                    Summary = "Get Route Names",
                    Description = "Returns registered OpenAPI operation IDs for Platform administration.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<List<RouteNameResponse>>)
                        },
                    }
                },
            };
    }
}
