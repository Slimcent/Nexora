using Nexora.Api.Documentation.Definitions.Keys;
using Nexora.Api.Documentation.Models;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Pagination;
using Nexora.Models.Results;

namespace Nexora.Api.Documentation.Definitions.EndpointDefinitions;

public static class UserDocumentation
{
    public static readonly IReadOnlyDictionary<string, ApiOperationDocumentation> Operations =
        new Dictionary<string, ApiOperationDocumentation>
        {
            [UserDocumentationKeys.GetUsers] = new ApiOperationDocumentation
            {
                Summary = "List user accounts",
                Description = "Filters by searchTerm, userTypeId, roleId, roleTypeId, organisationId, genderId, active, emailConfirmed and inclusive yyyy-MM-dd creation dates. Role and organisation filters match the same assignment. For example, use ?active=true&emailConfirmed=false&pageSize=10. Pages are ordered by last name, first name and user ID. Requires the Platform get-users permission.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<PagedResponse<UserResponse>>) },
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["400"] = CommonApiResponses.BadRequest(),
                }
            },
            [UserDocumentationKeys.GetUser] = new ApiOperationDocumentation
            {
                Summary = "Get a user account",
                Description = "Pass a userId in hyphenated GUID format in the query. Returns account details and role assignments with membership information where applicable. Requires the Platform get-user permission.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<UserResponse>) },
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                }
            },
            [UserDocumentationKeys.GetUserStatistics] = new ApiOperationDocumentation
            {
                Summary = "Get user statistics",
                Description = "Returns Staff and Customer account totals by activity, confirmation counts, and registration totals for the UTC day, month and year. Requires the Platform get-user-statistics permission.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<UserStatisticsResponse>) },
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                }
            },
            [UserDocumentationKeys.ToggleUserStatus] = new ApiOperationDocumentation
            {
                Summary = "Toggle a user account",
                Description = "Pass a JSON object with userId. Reverses account activity without changing Staff profile or membership status. Self-deactivation, Super Admin deactivation and deactivating the last eligible Owner are restricted. Requires the Platform toggle-user-status permission.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<string>) },
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The operation conflicts with the current account state."),
                }
            },
            [UserDocumentationKeys.ToggleUsersStatus] = new ApiOperationDocumentation
            {
                Summary = "Toggle user accounts in bulk",
                Description = "Pass a JSON object containing userIds, for example { \"userIds\": [\"11111111-1111-1111-1111-111111111111\"] }. Returns toggled and skipped collections. Skipped entries include the user ID and a reason, including for repeated or missing IDs. Requires the Platform toggle-users-status permission.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<ToggleUsersStatusResponse>) },
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["409"] = CommonApiResponses.Conflict("The operation conflicts with the current account state."),
                }
            },
            [UserDocumentationKeys.UnlockUser] = new ApiOperationDocumentation
            {
                Summary = "Unlock a user account",
                Description = "Pass a JSON object with userId. Clears lockout and resets the failed-access count for a locked account. Returns the user ID. Requires the Platform unlock-user permission.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<string>) },
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                }
            },
            [UserDocumentationKeys.UnlockUsers] = new ApiOperationDocumentation
            {
                Summary = "Unlock user accounts in bulk",
                Description = "Pass a JSON object with a userIds array. Returns unlocked and skipped collections, including reasons for missing, repeated and unlocked accounts. Requires the Platform unlock-users permission.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<UnlockUsersResponse>) },
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["409"] = CommonApiResponses.Conflict("The operation conflicts with the current account state."),
                }
            },
        };
}