using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nexora.Api.Documentation.Attributes;
using Nexora.Api.Documentation.Definitions.Keys;
using Nexora.Api.Extensions;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Enums;
using Nexora.Models.Pagination;
using Nexora.Models.Results;
using Shared.Application.Infrastructures.Authorization;
using Shared.Application.Interfaces;

namespace Nexora.Api.Controllers;

[ApiController]
[Route("api/menus")]
public sealed class MenuController : BaseController
{
    private readonly IMenuService _menuService;

    public MenuController(IMenuService menuService)
    {
        _menuService = menuService;
    }


    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPost("add-menu", Name = "create-menu")]
    [ApiDocumentation(MenuDocumentationKeys.AddMenu)]
    public async Task<IActionResult> AddMenu([FromBody] CreateUpdateMenuRequest request)
    {
        Result<MenuResponse> result = await _menuService.AddMenu(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPut("update-menu", Name = "update-menu")]
    [ApiDocumentation(MenuDocumentationKeys.UpdateMenu)]
    public async Task<IActionResult> UpdateMenu([FromQuery] MenuIdRequest menu, [FromBody] CreateUpdateMenuRequest request)
    {
        Result<MenuResponse> result = await _menuService.UpdateMenu(menu.MenuId, request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPatch("activation-toggle-menu", Name = "activation-toggle-menu")]
    [ApiDocumentation(MenuDocumentationKeys.ActivationToggle)]
    public async Task<IActionResult> ActivationToggle([FromQuery] MenuIdRequest request)
    {
        Result<bool> result = await _menuService.ActivationToggle(request.MenuId);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-menu", Name = "get-menu")]
    [ApiDocumentation(MenuDocumentationKeys.GetMenu)]
    public async Task<IActionResult> GetMenu([FromQuery] MenuIdRequest request)
    {
        Result<MenuResponse> result = await _menuService.GetMenu(request.MenuId);
        return result.ToActionResult(HttpContext);
    }

    [HttpPost("get-menu-items", Name = "get-menu-items")]
    [ApiDocumentation(MenuDocumentationKeys.GetMenuItems)]
    public async Task<IActionResult> GetMenuItems([FromBody] MenuItemsRequest request)
    {
        Result<IEnumerable<string>> result = await _menuService.GetMenuItems(request.Claims);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpDelete("delete-menu", Name = "delete-menu")]
    [ApiDocumentation(MenuDocumentationKeys.DeleteMenu)]
    public async Task<IActionResult> DeleteMenu([FromQuery] MenuIdRequest request)
    {
        Result<bool> result = await _menuService.DeleteMenu(request.MenuId);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPost("add-menu-claim", Name = "add-claims-to-menu")]
    [ApiDocumentation(MenuDocumentationKeys.AddMenuClaim)]
    public async Task<IActionResult> AddMenuClaim([FromBody] AddClaimsToMenuRequest request)
    {
        Result<bool> result = await _menuService.AddMenuClaim(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpDelete("delete-menu-claim", Name = "delete-menu-claim")]
    [ApiDocumentation(MenuDocumentationKeys.DeleteMenuClaim)]
    public async Task<IActionResult> DeleteMenuClaim([FromBody] AddClaimsToMenuRequest request)
    {
        Result<bool> result = await _menuService.DeleteMenuClaim(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPatch("activation-toggle-menu-claim", Name = "activation-toggle-menu-claim")]
    [ApiDocumentation(MenuDocumentationKeys.ActivationToggleMenuClaim)]
    public async Task<IActionResult> ActivationToggleMenuClaim([FromBody] AddClaimsToMenuRequest request)
    {
        Result<bool> result = await _menuService.ActivationToggleMenuClaim(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-paged-menu-claims", Name = "get-paged-menu-claims")]
    [ApiDocumentation(MenuDocumentationKeys.GetPagedMenuClaims)]
    public async Task<IActionResult> GetPagedMenuClaims([FromQuery] MenuAndClaimRequest request)
    {
        Result<PagedResponse<MenuClaimResponse>> result = await _menuService.GetMenuClaims(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-menu-claims", Name = "get-menu-claims")]
    [ApiDocumentation(MenuDocumentationKeys.GetMenuClaims)]
    public async Task<IActionResult> GetMenuClaims([FromQuery] GetMenuClaimsRequest request)
    {
        Result<List<MenuClaimResponse>> result = await _menuService.GetMenuClaims(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-all-menus", Name = "get-all-menus")]
    [ApiDocumentation(MenuDocumentationKeys.GetAllMenus)]
    public async Task<IActionResult> GetAllMenus([FromQuery] MenuRequest request)
    {
        Result<PagedResponse<MenuResponse>> result = await _menuService.GetAllMenus(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-menus-with-claims", Name = "get-menus-with-claims")]
    [ApiDocumentation(MenuDocumentationKeys.GetMenusWithClaims)]
    public async Task<IActionResult> GetMenusWithClaims([FromQuery] MenuRequest request)
    {
        Result<PagedResponse<MenuResponse>> result = await _menuService.GetMenusWithClaims(request);
        return result.ToActionResult(HttpContext);
    }
}