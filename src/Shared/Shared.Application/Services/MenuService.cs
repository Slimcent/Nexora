using AutoMapper;
using Microsoft.Extensions.Logging;
using System.Data;
using Microsoft.EntityFrameworkCore;
using Nexora.Data.Pagination;
using Nexora.Data.Interfaces;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Pagination;
using Nexora.Models.Results;
using Shared.Application.Interfaces;

namespace Shared.Application.Services;

public sealed class MenuService : IMenuService
{
    private readonly IRepository<Menu> _menuRepo;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    private readonly ILogger<MenuService> _logger;

    public MenuService(IServiceFactory serviceFactory)
    {
        _unitOfWork = serviceFactory.GetService<IUnitOfWork>();
        _menuRepo = _unitOfWork.GetRepository<Menu>();
        _mapper = serviceFactory.GetService<IMapper>();
        _logger = serviceFactory.GetService<ILogger<MenuService>>();
    }

    public async Task<Result<MenuResponse>> AddMenu(CreateUpdateMenuRequest request)
    {
        _logger.LogInformation("Creating a menu.");

        string name = request.Name;

        await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

        bool menuExists = await _menuRepo.GetQueryable(x => x.Active && x.Name.Trim().ToLower() == name.ToLower()).AnyAsync();
        if (menuExists)
        {
            _logger.LogWarning("AddMenu failed: {Reason}", "A menu already uses the name.");
            return Result<MenuResponse>.Conflict($"A menu with the name '{name}' already exists.");
        }

        Menu menu = _mapper.Map<Menu>(request);
        menu.Name = name;

        int lastOrderId = await _menuRepo.GetQueryable(x => x.ParentMenuId == null).MaxAsync(x => (int?)x.OrderId) ?? -1;
        menu.OrderId = lastOrderId + 1;

        await _menuRepo.AddAsync(menu);

        await transaction.CommitAsync();

        _logger.LogInformation("Menu {MenuId} was created.", menu.Id);
        return Result<MenuResponse>.Created(_mapper.Map<MenuResponse>(menu));
    }

    public async Task<Result<MenuResponse>> UpdateMenu(string id, CreateUpdateMenuRequest request)
    {
        _logger.LogInformation("Updating menu {MenuId}.", id);

        Menu? menu = await _menuRepo.GetSingleByAsync(x => x.Id == id, tracking: true);
        if (menu is null)
        {
            _logger.LogWarning("UpdateMenu failed: {Reason}", "Menu not found.");
            return Result<MenuResponse>.NotFound("Menu not found.");
        }

        if (!menu.Active)
        {
            _logger.LogWarning("UpdateMenu failed: {Reason}", "The menu is inactive.");
            return Result<MenuResponse>.ValidationError("The menu is inactive.");
        }

        string name = request.Name;

        bool menuExists = await _menuRepo.GetQueryable(x => x.Id != id && x.Active && x.Name.Trim().ToLower() == name.ToLower()).AnyAsync();
        if (menuExists)
        {
            _logger.LogWarning("UpdateMenu failed: {Reason}", "A menu already uses the name.");
            return Result<MenuResponse>.Conflict($"A menu with the name '{name}' already exists.");
        }

        if (!string.Equals(menu.Name, name, StringComparison.Ordinal))
        {
            menu.Name = name;
            menu.UpdatedAt = DateTime.UtcNow;

            await _menuRepo.UpdateAsync(menu);
        }

        _logger.LogInformation("Menu {MenuId} update completed.", id);
        return Result<MenuResponse>.Success(_mapper.Map<MenuResponse>(menu));
    }

    public async Task<Result<bool>> ActivationToggle(string id)
    {
        _logger.LogInformation("Toggling menu {MenuId}.", id);

        Menu? menu = await _menuRepo.GetSingleByAsync(x => x.Id == id, tracking: true);
        if (menu is null)
        {
            _logger.LogWarning("ActivationToggle failed: {Reason}", "Menu not found.");
            return Result<bool>.NotFound("Menu not found.");
        }

        if (!menu.Active)
        {
            string name = menu.Name.Trim();

            bool menuExists = await _menuRepo.AnyAsync(x => x.Id != id && x.Active && x.Name.Trim().ToLower() == name.ToLower());

            if (menuExists)
            {
                _logger.LogWarning("ActivationToggle failed: {Reason}", "An active menu already uses the name.");
                return Result<bool>.Conflict($"The menu '{name}' cannot be activated because another active menu already uses that name.");
            }
        }

        menu.Active = !menu.Active;
        menu.UpdatedAt = DateTime.UtcNow;

        await _menuRepo.UpdateAsync(menu);

        _logger.LogInformation("Menu {MenuId} activation changed to {Active}.", id, menu.Active);
        return Result<bool>.Success(menu.Active);
    }

    public async Task<Result<MenuResponse>> GetMenu(string id)
    {
        _logger.LogDebug("Retrieving menu {MenuId}.", id);

        Menu? menu = await _menuRepo.GetSingleByAsync(x => x.Id == id && x.Active, include: x => x.Include(m => m.MenuClaims));

        if (menu is null)
        {
            _logger.LogWarning("GetMenu failed: {Reason}", "Menu not found.");
            return Result<MenuResponse>.NotFound("Menu not found.");
        }

        MenuResponse response = _mapper.Map<MenuResponse>(menu);

        _logger.LogDebug("Menu {MenuId} was retrieved.", id);
        return Result<MenuResponse>.Success(response);
    }

    public async Task<Result<bool>> DeleteMenu(string menuId)
    {
        _logger.LogInformation("Deleting menu {MenuId}.", menuId);

        Menu? menu = await _menuRepo.GetSingleByAsync(x => x.Id == menuId, include: x => x.Include(m => m.MenuClaims), tracking: true);
        if (menu is null)
        {
            _logger.LogWarning("DeleteMenu failed: {Reason}", "Menu not found.");
            return Result<bool>.NotFound("Menu not found.");
        }

        if (menu.MenuClaims.Any())
        {
            _logger.LogWarning("DeleteMenu failed: {Reason}", "Menu cannot be deleted because it has associated permissions.");
            return Result<bool>.Conflict("Menu cannot be deleted because it has associated permissions.");
        }

        bool hasChildMenus = await _menuRepo.AnyAsync(x => x.ParentMenuId == menuId);
        if (hasChildMenus)
        {
            _logger.LogWarning("DeleteMenu failed: {Reason}", "Menu cannot be deleted because it has child menus.");
            return Result<bool>.Conflict("Menu cannot be deleted because it has child menus.");
        }

        await _menuRepo.DeleteAsync(menu);

        _logger.LogInformation("Menu {MenuId} was deleted.", menuId);
        return Result<bool>.Success(true);
    }

    public async Task<Result<IEnumerable<MenuClaimsResponse>>> GetMenuItems(List<ClaimMenuResponse> claims, long roleTypeId)
    {
        _logger.LogDebug("Retrieving menu items.");

        List<string> claimValues = claims.Select(x => x.Claim).Distinct().ToList();

        List<Menu> menus = await _menuRepo.GetQueryable(m => m.Active
            && m.MenuClaims.Any(c => c.Active && c.RoleTypeId == roleTypeId && claimValues.Contains(c.ClaimValue)))
            .Include(m => m.MenuClaims.Where(c => c.Active && c.RoleTypeId == roleTypeId && claimValues.Contains(c.ClaimValue)))
            .OrderBy(m => m.OrderId)
            .ThenBy(m => m.Id)
            .ToListAsync();

        List<MenuClaimsResponse> menuItems = menus.Select(m => new MenuClaimsResponse
        {
            MenuId = m.Id,
            Menu = m.Name,
            Claims = m.MenuClaims.Where(c => claims.Any(x => x.Claim == c.ClaimValue
                && (x.MenuId == null || x.MenuId == m.Id)))
                .Select(c => c.ClaimValue)
                .Distinct()
                .ToList()
        })
        .Where(m => m.Claims.Any())
        .ToList();

        _logger.LogDebug("Retrieved {MenuCount} menu items.", menuItems.Count);

        return Result<IEnumerable<MenuClaimsResponse>>.Success(menuItems);
    }

    public async Task<Result<bool>> AddMenuClaim(AddClaimsToMenuRequest request)
    {
        _logger.LogInformation("Adding claims to menu {MenuId}.", request.MenuId);

        Menu? menu = await _menuRepo.GetSingleByAsync(x => x.Id == request.MenuId, include: x => x.Include(m => m.MenuClaims), tracking: true);
        if (menu is null)
        {
            _logger.LogWarning("AddMenuClaim failed: {Reason}", "Menu not found.");
            return Result<bool>.NotFound("Menu not found.");
        }

        if (!menu.Active)
        {
            _logger.LogWarning("AddMenuClaim failed: {Reason}", "The menu is inactive.");
            return Result<bool>.ValidationError("The menu is inactive.");
        }

        List<string> claims = request.Claims.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        if (!menu.MenuClaims.Any(x => x.RoleTypeId == request.RoleTypeId))
        {
            foreach (string claim in claims)
            {
                menu.MenuClaims.Add(new MenuClaim
                {
                    MenuId = menu.Id,
                    RoleTypeId = request.RoleTypeId,
                    ClaimValue = claim
                });
            }
        }
        else
        {
            foreach (string claim in claims)
            {
                MenuClaim? existingClaim = menu.MenuClaims.FirstOrDefault(x => x.RoleTypeId == request.RoleTypeId && string.Equals(x.ClaimValue, claim, StringComparison.OrdinalIgnoreCase));
                if (existingClaim is null)
                {
                    menu.MenuClaims.Add(new MenuClaim
                    {
                        MenuId = menu.Id,
                        RoleTypeId = request.RoleTypeId,
                        ClaimValue = claim
                    });
                }
                else if (!existingClaim.Active)
                {
                    existingClaim.Active = true;
                    existingClaim.UpdatedAt = DateTime.UtcNow;
                }
            }
        }

        await _menuRepo.UpdateAsync(menu);

        _logger.LogInformation("Processed {ClaimCount} claim values for menu {MenuId}.", claims.Count, request.MenuId);
        return Result<bool>.Success(true);
    }

    public async Task<Result<bool>> DeleteMenuClaim(AddClaimsToMenuRequest request)
    {
        _logger.LogInformation("Deleting claims from menu {MenuId}.", request.MenuId);

        Menu? menu = await _menuRepo.GetSingleByAsync(x => x.Id == request.MenuId, include: x => x.Include(m => m.MenuClaims), tracking: true);
        if (menu is null)
        {
            _logger.LogWarning("DeleteMenuClaim failed: {Reason}", "Menu not found.");
            return Result<bool>.NotFound("Menu not found.");
        }

        if (!menu.Active)
        {
            _logger.LogWarning("DeleteMenuClaim failed: {Reason}", "The menu is inactive.");
            return Result<bool>.ValidationError("The menu is inactive.");
        }

        List<MenuClaim> claimsToDelete = menu.MenuClaims.Where(x => x.RoleTypeId == request.RoleTypeId && request.Claims.Contains(x.ClaimValue)).ToList();

        if (claimsToDelete.Count > 0)
        {
            await _unitOfWork.GetRepository<MenuClaim>().DeleteRangeAsync(claimsToDelete);
        }

        _logger.LogInformation("Deleted {ClaimCount} claims from menu {MenuId}.", claimsToDelete.Count, request.MenuId);
        return Result<bool>.Success(true);
    }

    public async Task<Result<bool>> ActivationToggleMenuClaim(AddClaimsToMenuRequest request)
    {
        _logger.LogInformation("Toggling claims for menu {MenuId}.", request.MenuId);

        Menu? menu = await _menuRepo.GetSingleByAsync(x => x.Id == request.MenuId, include: x => x.Include(m => m.MenuClaims), tracking: true);
        if (menu is null)
        {
            _logger.LogWarning("ActivationToggleMenuClaim failed: {Reason}", "Menu not found.");
            return Result<bool>.NotFound("Menu not found.");
        }

        if (!menu.Active)
        {
            _logger.LogWarning("ActivationToggleMenuClaim failed: {Reason}", "The menu is inactive.");
            return Result<bool>.ValidationError("The menu is inactive.");
        }

        List<MenuClaim> menuClaims = menu.MenuClaims.Where(x => x.RoleTypeId == request.RoleTypeId && request.Claims.Contains(x.ClaimValue)).ToList();
        if (menuClaims.Count == 0)
        {
            _logger.LogWarning("ActivationToggleMenuClaim failed: {Reason}", "No matching menu claims were found.");
            return Result<bool>.NotFound("No matching menu claims were found.");
        }

        foreach (MenuClaim claim in menuClaims)
        {
            claim.Active = !claim.Active;
            claim.UpdatedAt = DateTime.UtcNow;
        }

        await _menuRepo.UpdateAsync(menu);

        _logger.LogInformation("Toggled {ClaimCount} claims for menu {MenuId}.", menuClaims.Count, request.MenuId);
        return Result<bool>.Success(true);
    }

    public async Task<Result<PagedResponse<MenuClaimResponse>>> GetMenuClaims(MenuAndClaimRequest request)
    {
        _logger.LogDebug("Retrieving claim page {PageNumber} for menu {MenuId}.", request.PageNumber, request.MenuId);

        Menu? menu = await _menuRepo.GetSingleByAsync(x => x.Id == request.MenuId && x.Active);
        if (menu is null)
        {
            _logger.LogWarning("GetMenuClaims failed: {Reason}", "Menu not found.");
            return Result<PagedResponse<MenuClaimResponse>>.NotFound("Menu not found.");
        }

        IQueryable<MenuClaim> menuClaims = _menuRepo.GetQueryable(x => x.Id == request.MenuId).SelectMany(x => x.MenuClaims);

        if (!string.IsNullOrWhiteSpace(request.SearchTerm))
        {
            string searchTerm = request.SearchTerm.ToLower();
            menuClaims = menuClaims.Where(x => x.ClaimValue.ToLower().Contains(searchTerm));
        }

        if (!string.IsNullOrWhiteSpace(request.OrderBy) && !string.Equals(request.OrderBy.Trim(), nameof(MenuClaim.ClaimValue), StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Menu claim sorting supports claim value.", nameof(request));
        }
        PagedList<MenuClaim> pagedItems = await menuClaims.GetPagedItems(request, x => x.Id, x => x.OrderBy(c => c.ClaimValue));

        PagedResponse<MenuClaimResponse> response = _mapper.Map<PagedResponse<MenuClaimResponse>>(pagedItems);

        _logger.LogDebug("Retrieved a claim page for menu {MenuId}.", request.MenuId);
        return Result<PagedResponse<MenuClaimResponse>>.Success(response);
    }

    public async Task<Result<List<MenuClaimResponse>>> GetMenuClaims(GetMenuClaimsRequest request)
    {
        _logger.LogDebug("Retrieving claims for menu {MenuId}.", request.MenuId);

        Menu? menu = await _menuRepo.GetSingleByAsync(x => x.Id == request.MenuId);
        if (menu is null)
        {
            _logger.LogWarning("GetMenuClaims failed: {Reason}", "Menu not found.");
            return Result<List<MenuClaimResponse>>.NotFound("Menu not found.");
        }

        IQueryable<MenuClaim> menuClaims = _menuRepo.GetQueryable(x => x.Id == request.MenuId).SelectMany(x => x.MenuClaims);

        if (request.RoleTypeId.HasValue)
        {
            menuClaims = menuClaims.Where(x => x.RoleTypeId == request.RoleTypeId.Value);
        }

        if (request.Active.HasValue)
        {
            menuClaims = menuClaims.Where(x => x.Active == request.Active.Value);
        }

        List<MenuClaim> claims = await menuClaims.OrderBy(x => x.ClaimValue).ThenBy(x => x.Id).ToListAsync();

        List<MenuClaimResponse> response = _mapper.Map<List<MenuClaimResponse>>(claims);

        _logger.LogDebug("Retrieved {ClaimCount} claims for menu {MenuId}.", claims.Count, request.MenuId);
        return Result<List<MenuClaimResponse>>.Success(response);
    }


    public async Task<Result<PagedResponse<MenuResponse>>> GetAllMenus(MenuRequest request)
    {
        _logger.LogDebug("Retrieving menu page {PageNumber}.", request.PageNumber);

        IQueryable<Menu> menus = _menuRepo.GetQueryable();

        if (request.Active.HasValue)
        {
            menus = menus.Where(x => x.Active == request.Active.Value);
        }

        if (request.RoleTypeId.HasValue)
        {
            menus = menus.Where(x => x.MenuClaims.Any(c => c.RoleTypeId == request.RoleTypeId.Value));
        }

        if (!string.IsNullOrWhiteSpace(request.SearchTerm))
        {
            string searchTerm = request.SearchTerm.ToLower();
            menus = menus.Where(x => x.Name.ToLower().Contains(searchTerm));
        }

        IQueryable<MenuResponse> menuResponses = menus.Select(x => new MenuResponse
        {
            Id = x.Id,
            Name = x.Name,
            Active = x.Active,
            OrderId = x.OrderId,
            ClaimCount = request.RoleTypeId.HasValue
                ? x.MenuClaims.LongCount(c => c.RoleTypeId == request.RoleTypeId.Value)
                : x.MenuClaims.LongCount()
        });

        if (!string.IsNullOrWhiteSpace(request.OrderBy) && !string.Equals(request.OrderBy.Trim(), nameof(MenuResponse.Name), StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Menu sorting supports name.", nameof(request));
        }
        PagedList<MenuResponse> pagedMenus = await menuResponses.GetPagedItems(request, x => x.Id, x => x.OrderBy(m => m.Name));

        PagedResponse<MenuResponse> response = _mapper.Map<PagedResponse<MenuResponse>>(pagedMenus);

        _logger.LogDebug("Retrieved menu page {PageNumber}.", request.PageNumber);
        return Result<PagedResponse<MenuResponse>>.Success(response);
    }

    public async Task<Result<PagedResponse<MenuResponse>>> GetMenusWithClaims(MenuRequest request)
    {
        _logger.LogDebug("Retrieving menu page {PageNumber} with claims.", request.PageNumber);

        IQueryable<Menu> menus = _menuRepo.GetQueryable();

        if (request.Active.HasValue)
        {
            menus = menus.Where(x => x.Active == request.Active.Value);
        }

        if (request.RoleTypeId.HasValue)
        {
            menus = menus.Where(x => x.MenuClaims.Any(c => c.RoleTypeId == request.RoleTypeId.Value));
        }

        if (!string.IsNullOrWhiteSpace(request.SearchTerm))
        {
            string searchTerm = request.SearchTerm.ToLower();
            menus = menus.Where(x => x.Name.ToLower().Contains(searchTerm));
        }

        IQueryable<MenuResponse> menuResponses = menus
            .Select(x => new MenuResponse
            {
                Id = x.Id,
                Name = x.Name,
                Active = x.Active,

                OrderId = x.OrderId,
                ClaimCount = request.RoleTypeId.HasValue
                    ? x.MenuClaims.LongCount(c =>
                        c.RoleTypeId == request.RoleTypeId.Value)
                    : x.MenuClaims.LongCount(),

                Claims = x.MenuClaims
                    .Where(c => !request.RoleTypeId.HasValue ||
                        c.RoleTypeId == request.RoleTypeId.Value)
                    .OrderBy(c => c.ClaimValue)
                    .Select(c => new MenuClaimResponse
                    {
                        Id = c.Id,
                        Name = c.ClaimValue,
                        RoleTypeId = c.RoleTypeId,
                        Active = c.Active
                    })
                    .ToList()
            });

        if (!string.IsNullOrWhiteSpace(request.OrderBy) && !string.Equals(request.OrderBy.Trim(), nameof(MenuResponse.Name), StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Menu sorting supports name.", nameof(request));
        }
        PagedList<MenuResponse> pagedMenus = await menuResponses.GetPagedItems(request, x => x.Id, x => x.OrderBy(m => m.Name));

        PagedResponse<MenuResponse> response = _mapper.Map<PagedResponse<MenuResponse>>(pagedMenus);

        _logger.LogDebug("Retrieved menu page {PageNumber} with claims.", request.PageNumber);
        return Result<PagedResponse<MenuResponse>>.Success(response);
    }
}