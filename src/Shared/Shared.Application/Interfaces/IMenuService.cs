using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Pagination;
using Nexora.Models.Results;

namespace Shared.Application.Interfaces;

public interface IMenuService
{
    Task<Result<MenuResponse>> AddMenu(CreateUpdateMenuRequest request);
    Task<Result<MenuResponse>> UpdateMenu(string id, CreateUpdateMenuRequest request);
    Task<Result<bool>> ActivationToggle(string id);
    Task<Result<MenuResponse>> GetMenu(string id);
    Task<Result<IEnumerable<MenuClaimsResponse>>> GetMenuItems(List<ClaimMenuResponse> claims, long roleTypeId);
    Task<Result<bool>> DeleteMenu(string menuId);
    Task<Result<bool>> AddMenuClaim(AddClaimsToMenuRequest request);
    Task<Result<bool>> DeleteMenuClaim(AddClaimsToMenuRequest request);
    Task<Result<bool>> ActivationToggleMenuClaim(AddClaimsToMenuRequest request);
    Task<Result<PagedResponse<MenuClaimResponse>>> GetMenuClaims(MenuAndClaimRequest request);
    Task<Result<List<MenuClaimResponse>>> GetMenuClaims(GetMenuClaimsRequest request);
    Task<Result<PagedResponse<MenuResponse>>> GetAllMenus(MenuRequest request);
    Task<Result<PagedResponse<MenuResponse>>> GetMenusWithClaims(MenuRequest request);
}