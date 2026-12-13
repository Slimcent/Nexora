using Nexora.Api.Documentation.Definitions.Keys;
using Nexora.Api.Documentation.Models;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Pagination;
using Nexora.Models.Results;

namespace Nexora.Api.Documentation.Definitions.EndpointDefinitions;

public static class MenuDocumentation
{
    public static readonly IReadOnlyDictionary<string, ApiOperationDocumentation> Operations =
        new Dictionary<string, ApiOperationDocumentation>
        {
            [MenuDocumentationKeys.AddMenu] = new ApiOperationDocumentation
            {
                Summary = "Add menu",
                Description = "Creates an active root menu at the end of the display order.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["201"] = new ApiResponseDocumentation { Description = "Creates an active root menu at the end of the display order.", ResponseType = typeof(SuccessResponse<MenuResponse>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["409"] = CommonApiResponses.Conflict("The requested change conflicts with the current menu state."),
                }
            },
            [MenuDocumentationKeys.UpdateMenu] = new ApiOperationDocumentation
            {
                Summary = "Update menu",
                Description = "Renames the specified active menu.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "Renames the specified active menu.", ResponseType = typeof(SuccessResponse<MenuResponse>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The requested change conflicts with the current menu state."),
                }
            },
            [MenuDocumentationKeys.ActivationToggle] = new ApiOperationDocumentation
            {
                Summary = "Activation toggle menu",
                Description = "Reverses the menu activation state and returns the new state.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "Reverses the menu activation state and returns the new state.", ResponseType = typeof(SuccessResponse<bool>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The requested change conflicts with the current menu state."),
                }
            },
            [MenuDocumentationKeys.GetMenu] = new ApiOperationDocumentation
            {
                Summary = "Get menu",
                Description = "Retrieves an active menu by identifier.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "Retrieves an active menu by identifier.", ResponseType = typeof(SuccessResponse<MenuResponse>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                }
            },
            [MenuDocumentationKeys.GetMenuItems] = new ApiOperationDocumentation
            {
                Summary = "Get menu items",
                Description = "Returns ordered active menu names associated with the submitted claim values.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "Returns ordered active menu names associated with the submitted claim values.", ResponseType = typeof(SuccessResponse<IEnumerable<string>>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                }
            },
            [MenuDocumentationKeys.DeleteMenu] = new ApiOperationDocumentation
            {
                Summary = "Delete menu",
                Description = "Deletes a menu when it has no child menus or associated permissions.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "Deletes a menu when it has no child menus or associated permissions.", ResponseType = typeof(SuccessResponse<bool>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The requested change conflicts with the current menu state."),
                }
            },
            [MenuDocumentationKeys.AddMenuClaim] = new ApiOperationDocumentation
            {
                Summary = "Add menu claim",
                Description = "Adds missing menu claims and reactivates existing inactive matches.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "Adds missing menu claims and reactivates existing inactive matches.", ResponseType = typeof(SuccessResponse<bool>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                }
            },
            [MenuDocumentationKeys.DeleteMenuClaim] = new ApiOperationDocumentation
            {
                Summary = "Delete menu claim",
                Description = "Deletes the specified claims for the selected menu and role type.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "Deletes the specified claims for the selected menu and role type.", ResponseType = typeof(SuccessResponse<bool>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                }
            },
            [MenuDocumentationKeys.ActivationToggleMenuClaim] = new ApiOperationDocumentation
            {
                Summary = "Activation toggle menu claim",
                Description = "Reverses the activation state of matching menu claims.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "Reverses the activation state of matching menu claims.", ResponseType = typeof(SuccessResponse<bool>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                }
            },
            [MenuDocumentationKeys.GetPagedMenuClaims] = new ApiOperationDocumentation
            {
                Summary = "Get paged menu claims",
                Description = "Searches and paginates the claim values of an active menu.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "Searches and paginates the claim values of an active menu.", ResponseType = typeof(SuccessResponse<PagedResponse<MenuClaimResponse>>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                }
            },
            [MenuDocumentationKeys.GetMenuClaims] = new ApiOperationDocumentation
            {
                Summary = "Get menu claims",
                Description = "Retrieves menu claims filtered by role type and activation status when supplied.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "Retrieves menu claims filtered by role type and activation status when supplied.", ResponseType = typeof(SuccessResponse<List<MenuClaimResponse>>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                }
            },
            [MenuDocumentationKeys.GetAllMenus] = new ApiOperationDocumentation
            {
                Summary = "Get all menus",
                Description = "Retrieves paginated menus and counts with optional filters.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "Retrieves paginated menus and counts with optional filters.", ResponseType = typeof(SuccessResponse<PagedResponse<MenuResponse>>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                }
            },
            [MenuDocumentationKeys.GetMenusWithClaims] = new ApiOperationDocumentation
            {
                Summary = "Get menus with claims",
                Description = "Retrieves paginated menus with claim details within the requested role type.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "Retrieves paginated menus with claim details within the requested role type.", ResponseType = typeof(SuccessResponse<PagedResponse<MenuResponse>>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                }
            },
        };
}