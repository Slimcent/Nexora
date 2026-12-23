using Nexora.Api.Documentation.Definitions.Keys;
using Nexora.Api.Documentation.Models;
using Nexora.Models.Results;
using Nexora.Models.Dtos.Responses;

namespace Nexora.Api.Documentation.Definitions.EndpointDefinitions;

public static class StaffDocumentation
{
    public static readonly IReadOnlyDictionary<string, ApiOperationDocumentation> Operations =
        new Dictionary<string, ApiOperationDocumentation>
        {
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