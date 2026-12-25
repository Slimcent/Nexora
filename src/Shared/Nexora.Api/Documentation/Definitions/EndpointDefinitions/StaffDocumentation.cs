using Nexora.Api.Documentation.Definitions.Keys;
using Nexora.Api.Documentation.Models;
using Nexora.Models.Results;
using Nexora.Models.Pagination;
using Nexora.Models.Dtos.Responses;

namespace Nexora.Api.Documentation.Definitions.EndpointDefinitions;

public static class StaffDocumentation
{
    public static readonly IReadOnlyDictionary<string, ApiOperationDocumentation> Operations =
        new Dictionary<string, ApiOperationDocumentation>
        {
            [StaffDocumentationKeys.CreateStaffs] = new ApiOperationDocumentation
            {
                Summary = "Create Staff accounts in bulk",
                Description = "Accepts a nonempty JSON array of Staff creation requests. Each item supplies firstName, lastName, email, password, phoneNumber, genderId, userTypeId and roleId. Select an active Platform role other than Super Admin. Accounts receive generated passwords and setup emails are queued after commit. The response data is a creation summary, for example: 2 staff members were created successfully. Requires the Platform create-staffs permission.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["201"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<string>) },
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The operation conflicts with the current account state."),
                }
            },
            [StaffDocumentationKeys.GetStaffs] = new ApiOperationDocumentation
            {
                Summary = "List Staff accounts",
                Description = "Filters by searchTerm (first name, last name or email), roleId, genderId, staffActive, userActive and inclusive yyyy-MM-dd creation dates. For example, use ?staffActive=true&userActive=false&pageSize=10. Results contain Staff profiles, account details and Platform roles, ordered by last name, first name and Staff ID. Requires the Platform get-staffs permission.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<PagedResponse<StaffDetailsResponse>>) },
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["400"] = CommonApiResponses.BadRequest(),
                }
            },
            [StaffDocumentationKeys.GetStaffStatistics] = new ApiOperationDocumentation
            {
                Summary = "Get Staff statistics",
                Description = "Returns Staff profile and account activity counts, Super Admin and Support counts, and registration totals for the UTC day, month and year. Requires the Platform get-staff-statistics permission.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<StaffStatisticsResponse>) },
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                }
            },
            [StaffDocumentationKeys.CreateStaff] = new ApiOperationDocumentation
            {
                Summary = "Create staff account",
                Description = "Creates a Staff profile and Identity account with an active Platform role.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["201"] = new ApiResponseDocumentation { Description = "The Staff account was created.", ResponseType = typeof(SuccessResponse<string>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("An account already uses the email address.")
                }
            },
            [StaffDocumentationKeys.UpdateStaff] = new ApiOperationDocumentation
            {
                Summary = "Update staff information",
                Description = "Updates editable Staff and user information and optionally saves a personal address.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The updated staff ID.", ResponseType = typeof(SuccessResponse<string>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["404"] = CommonApiResponses.NotFound()
                }
            },
            [StaffDocumentationKeys.ToggleStaffStatus] = new ApiOperationDocumentation
            {
                Summary = "Toggle staff status",
                Description = "Reverses the active state of the existing staff record.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The staff ID.", ResponseType = typeof(SuccessResponse<string>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("A concurrent write conflicted with the status toggle.")
                }
            },
            [StaffDocumentationKeys.GetStaff] = new ApiOperationDocumentation
            {
                Summary = "Read a Staff profile",
                Description = "Reads the profile by its associated user ID.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "Read a Staff profile.", ResponseType = typeof(SuccessResponse<StaffDetailsResponse>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["404"] = CommonApiResponses.NotFound()
                }
            }
        };
}