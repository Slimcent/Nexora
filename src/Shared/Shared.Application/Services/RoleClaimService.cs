using System.Data;
using System.Data.Common;
using AutoMapper;
using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.OpenApi;
using Nexora.Caching.Interfaces;
using Nexora.Data.Pagination;
using Nexora.Data.Interfaces;
using Nexora.Models.Configurations;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Interfaces;
using Nexora.Models.Pagination;
using Nexora.Models.Results;
using Shared.Application.Caching.Tags;
using Shared.Application.Interfaces;
using Swashbuckle.AspNetCore.Swagger;

namespace Shared.Application.Services;

public class RoleClaimService : IRoleClaimService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly IMapper _mapper;
    private readonly IRepository<ApplicationRole> _roleRepo;
    private readonly IRepository<ApplicationUserRole> _userRoleRepo;
    private readonly IRepository<ApplicationUserClaim> _userClaimRepo;
    private readonly IRepository<Organisation> _organisationRepo;
    private readonly IRepository<Menu> _menuRepo;
    private readonly IRepository<ApplicationRoleClaim> _roleClaimRepo;
    private readonly IRepository<UserClaimBlacklist> _userClaimBlacklistRepo;
    private readonly IRepository<OrganisationRoleClaim> _organisationRolePermissionRepo;
    private readonly IRepository<OrganisationUserClaim> _organisationUserPermissionRepo;
    private readonly IRepository<OrganisationMembership> _membershipRepo;
    private readonly IDataProtector _roleCursorProtector;
    private readonly IServiceFactory _serviceFactory;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<RoleClaimService> _logger;
    private readonly ICacheService _cacheService;

    public RoleClaimService(IServiceFactory serviceFactory)
    {
        _userManager = serviceFactory.GetService<UserManager<ApplicationUser>>();
        _roleManager = serviceFactory.GetService<RoleManager<ApplicationRole>>();
        _mapper = serviceFactory.GetService<IMapper>();
        _unitOfWork = serviceFactory.GetService<IUnitOfWork>();
        _httpContextAccessor = serviceFactory.GetService<IHttpContextAccessor>();
        _roleRepo = _unitOfWork.GetRepository<ApplicationRole>();
        _userRoleRepo = _unitOfWork.GetRepository<ApplicationUserRole>();
        _userClaimRepo = _unitOfWork.GetRepository<ApplicationUserClaim>();
        _userClaimBlacklistRepo = _unitOfWork.GetRepository<UserClaimBlacklist>();
        _organisationRepo = _unitOfWork.GetRepository<Organisation>();
        _menuRepo = _unitOfWork.GetRepository<Menu>();
        _roleClaimRepo = _unitOfWork.GetRepository<ApplicationRoleClaim>();
        _organisationRolePermissionRepo = _unitOfWork.GetRepository<OrganisationRoleClaim>();
        _organisationUserPermissionRepo = _unitOfWork.GetRepository<OrganisationUserClaim>();
        _membershipRepo = _unitOfWork.GetRepository<OrganisationMembership>();
        _logger = serviceFactory.GetService<ILogger<RoleClaimService>>();
        _cacheService = serviceFactory.GetService<ICacheService>();
        _serviceFactory = serviceFactory;
        _roleCursorProtector = serviceFactory.GetService<IDataProtectionProvider>().CreateProtector("RoleClaimService.RoleCursor.v1");
    }

    public Task<Result<List<RouteNameResponse>>> GetRouteNames()
    {
        ISwaggerProvider provider = _serviceFactory.GetService<ISwaggerProvider>();

        OpenApiDocument document = provider.GetSwagger("v1");

        List<RouteNameResponse> operationIds = document.Paths.Values
            .SelectMany(x => x.Operations?.Values ?? Enumerable.Empty<OpenApiOperation>())
            .Select(x => x.OperationId)
            .OfType<string>()
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .Select(x => new RouteNameResponse { Name = x })
            .ToList();

        return Task.FromResult(Result<List<RouteNameResponse>>.Success(operationIds));
    }

    public async Task<Result<RoleResponse>> CreateRole(CreateRoleRequest request)
    {
        _logger.LogInformation("Role creation requested for {RoleName}.", request.Name);

        NormalizedRole details = NormalizeRole(request);

        if (IsReservedRole(details.Name, details.Code))
        {
            return Result<RoleResponse>.Forbidden("The role name or code is reserved.");
        }

        bool roleExists = await _roleRepo.GetQueryable(x => x.NormalizedName == details.NormalizedName || x.Code == details.Code).AnyAsync();
        if (roleExists)
        {
            return Result<RoleResponse>.Conflict("A role with the same name or code already exists.");
        }

        RoleType? roleType = await _unitOfWork.GetRepository<RoleType>().GetQueryable(x => x.Id == request.RoleTypeId && x.Active, tracking: true).SingleOrDefaultAsync();
        if (roleType is null)
        {
            return Result<RoleResponse>.ValidationError("The selected role type does not exist or is inactive.");
        }

        ApplicationRole role = _mapper.Map<ApplicationRole>(request);
        role.Name = details.Name;
        role.Code = details.Code;
        role.Description = request.Description?.Trim() ?? string.Empty;
        role.RoleTypeId = roleType.Id;
        role.RoleType = roleType;
        role.IsSystemDefined = false;

        IdentityResult result;
        try
        {
            result = await _roleManager.CreateAsync(role);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            _unitOfWork.DiscardChanges();
            _logger.LogWarning("A competing write prevented creation of role {RoleName}.", details.Name);
            return Result<RoleResponse>.Conflict("A role with the same name or code already exists.");
        }

        if (!result.Succeeded)
        {
            _logger.LogWarning("Role creation failed for {RoleName}.", details.Name);
            if (result.Errors.Any(x => x.Code == nameof(IdentityErrorDescriber.DuplicateRoleName)))
            {
                return Result<RoleResponse>.Conflict("A role with the same name or code already exists.");
            }

            return Result<RoleResponse>.ValidationError("Role creation failed.",
                new Dictionary<string, string[]> { ["Role"] = result.Errors.Select(x => x.Description).ToArray() });
        }

        RoleResponse response = _mapper.Map<RoleResponse>(role);
        await _cacheService.RemoveByTag(CacheTags.Roles);

        _logger.LogInformation("Role {RoleId} created successfully.", role.Id);

        return Result<RoleResponse>.Created(response);
    }

    public async Task<Result<CreateRolesResponse>> CreateRoles(CreateRolesRequest request)
    {
        if (request.Roles is not { Count: > 0 })
        {
            return Result<CreateRolesResponse>.ValidationError("At least one role is required.");
        }

        _logger.LogInformation("Bulk role creation requested for {RoleCount} roles.", request.Roles.Count);

        Result<CreateRolesResponse> result;

        try
        {
            result = await _unitOfWork.ExecuteWithStrategyAsync<Result<CreateRolesResponse>>(async () =>
            {
                List<(ApplicationRole Role, long RoleTypeId)> requestedRoles = new(request.Roles.Count);

                foreach (CreateRoleRequest roleRequest in request.Roles)
                {
                    if (string.IsNullOrWhiteSpace(roleRequest.Name))
                    {
                        return Result<CreateRolesResponse>.ValidationError("A role name is required.");
                    }

                    NormalizedRole details = NormalizeRole(roleRequest);
                    ApplicationRole role = _mapper.Map<ApplicationRole>(roleRequest);
                    role.Name = details.Name;
                    role.NormalizedName = details.NormalizedName;
                    role.Code = details.Code;
                    role.Description = roleRequest.Description?.Trim() ?? string.Empty;
                    role.ConcurrencyStamp = Guid.NewGuid().ToString();

                    requestedRoles.Add((role, roleRequest.RoleTypeId));
                }

                string[] names = requestedRoles.Select(x => x.Role.NormalizedName!).Distinct().ToArray();
                string[] codes = requestedRoles.Select(x => x.Role.Code).Distinct().ToArray();

                IQueryable<ApplicationRole> existingRoles = _roleRepo.GetQueryable(x => names.Contains(x.NormalizedName!) || codes.Contains(x.Code));

                List<(string? Name, string Code)> existing = await existingRoles.Select(x => new ValueTuple<string?, string>(x.NormalizedName, x.Code)).ToListAsync();

                HashSet<string?> storedNames = new(existing.Select(x => x.Name), StringComparer.OrdinalIgnoreCase);
                HashSet<string> storedCodes = new(existing.Select(x => x.Code), StringComparer.OrdinalIgnoreCase);

                HashSet<string> newNames = new(StringComparer.OrdinalIgnoreCase);
                HashSet<string> newCodes = new(StringComparer.OrdinalIgnoreCase);

                List<(ApplicationRole Role, long RoleTypeId)> eligibleRoles = [];
                List<SkippedRoleResponse> skipped = [];


                foreach ((ApplicationRole role, long roleTypeId) in requestedRoles)
                {
                    bool duplicateRoleInRequest = newNames.Contains(role.NormalizedName!) || newCodes.Contains(role.Code);
                    string? reason = null;
                    if (IsReservedRole(role.Name!, role.Code))
                    {
                        reason = "The role name or code is reserved.";
                    }
                    else if (storedNames.Contains(role.NormalizedName) || storedCodes.Contains(role.Code))
                    {
                        reason = "A role with the same name or code already exists.";
                    }
                    else if (duplicateRoleInRequest)
                    {
                        reason = "The role name or code is repeated in the request.";
                    }

                    if (reason is not null)
                    {
                        skipped.Add(new SkippedRoleResponse { Name = role.Name!, Reason = reason });
                        continue;
                    }

                    newNames.Add(role.NormalizedName!);
                    newCodes.Add(role.Code);
                    eligibleRoles.Add((role, roleTypeId));
                }

                if (eligibleRoles.Count == 0)
                {
                    return Result<CreateRolesResponse>.Success(new CreateRolesResponse { Skipped = skipped });
                }

                long[] typeIds = eligibleRoles.Select(x => x.RoleTypeId).Distinct().ToArray();
                IQueryable<RoleType> requestedTypes = _unitOfWork.GetRepository<RoleType>().GetQueryable(x => typeIds.Contains(x.Id), tracking: true);
                Dictionary<long, RoleType> roleTypes = await requestedTypes.ToDictionaryAsync(x => x.Id);

                List<ApplicationRole> rolesToCreate = new(eligibleRoles.Count);
                foreach ((ApplicationRole role, long roleTypeId) in eligibleRoles)
                {
                    if (!roleTypes.TryGetValue(roleTypeId, out RoleType? roleType))
                    {
                        return Result<CreateRolesResponse>.ValidationError($"Role type '{roleTypeId}' does not exist.");
                    }

                    if (!roleType.Active)
                    {
                        return Result<CreateRolesResponse>.ValidationError($"Role type '{roleType.Name} ({roleType.Code})' is inactive.");
                    }

                    role.RoleType = roleType;
                    role.RoleTypeId = roleType.Id;
                    rolesToCreate.Add(role);
                }


                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.ReadCommitted);

                await _roleRepo.AddRangeAsync(rolesToCreate);

                List<RoleResponse> created = _mapper.Map<List<RoleResponse>>(rolesToCreate);

                await transaction.CommitAsync();
                return Result<CreateRolesResponse>.Created(new CreateRolesResponse { Created = created, Skipped = skipped });
            });
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            result = Result<CreateRolesResponse>.Conflict("A competing write created a role with the same name or code.");
        }

        if (result.Value is CreateRolesResponse response)
        {
            if (response.CreatedCount > 0)
            {
                await _cacheService.RemoveByTag(CacheTags.Roles);
            }

            _logger.LogInformation("Bulk role creation created {CreatedCount} roles and skipped {SkippedCount}.", response.CreatedCount, response.SkippedCount);
        }
        else
        {
            _logger.LogWarning("Bulk role creation failed with {Status}.", result.Status);
        }

        return result;
    }

    public async Task<Result<RoleResponse>> UpdateRole(UpdateRoleRequest request)
    {
        _logger.LogInformation("Role update requested for {RoleId}.", request.RoleId);

        Result<RoleResponse> result = await WithRoleWriteLock(request.RoleId, async () =>
        {
            ApplicationRole? role = await _roleRepo.GetSingleByAsync(x => x.Id == request.RoleId, tracking: true);
            if (role is null)
            {
                return Result<RoleResponse>.NotFound("The role does not exist.");
            }

            NormalizedRole details = NormalizeRole(request);

            if (role.IsSystemDefined || IsReservedRole(role.Name ?? string.Empty, role.Code) || IsReservedRole(details.Name, details.Code))
            {
                return Result<RoleResponse>.Forbidden("The role or requested name or code is reserved.");
            }

            if (await _roleRepo.AnyAsync(x => x.Id != role.Id && (x.NormalizedName == details.NormalizedName || x.Code == details.Code)))
            {
                return Result<RoleResponse>.Conflict("A role with the same name or code already exists.");
            }

            RoleType? roleType = await _unitOfWork.GetRepository<RoleType>().GetSingleByAsync(x => x.Id == request.RoleTypeId, tracking: true);
            string? roleTypeError = GetRoleTypeError(request.RoleTypeId, roleType);
            if (roleTypeError is not null)
            {
                return Result<RoleResponse>.ValidationError(roleTypeError);
            }

            if (role.RoleTypeId != roleType!.Id && await GetDependentRoleIds([role.Id]).AnyAsync())
            {
                return Result<RoleResponse>.Conflict("The role type cannot change while the role has users, organisation memberships or claims.");
            }

            ApplyRoleUpdate(role, request, details, roleType);

            try
            {
                IdentityResult update = await _roleManager.UpdateAsync(role);
                if (!update.Succeeded)
                {
                    _unitOfWork.DiscardChanges();
                    _logger.LogWarning("Identity rejected the update of role {RoleId}.", request.RoleId);
                    if (update.Errors.Any(x => x.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
                    {
                        return Result<RoleResponse>.Conflict("The role changed during the update.");
                    }

                    if (update.Errors.Any(x => x.Code == nameof(IdentityErrorDescriber.DuplicateRoleName)))
                    {
                        return Result<RoleResponse>.Conflict("A role with the same name or code already exists.");
                    }

                    return Result<RoleResponse>.ValidationError("Role update failed.",
                        new Dictionary<string, string[]> { ["Role"] = update.Errors.Select(x => x.Description).ToArray() });
                }
            }
            catch (DbUpdateConcurrencyException)
            {
                _unitOfWork.DiscardChanges();
                return Result<RoleResponse>.Conflict("The role changed during the update.");
            }
            catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
            {
                _unitOfWork.DiscardChanges();
                return Result<RoleResponse>.Conflict("A role with the same name or code already exists.");
            }

            return Result<RoleResponse>.Success(_mapper.Map<RoleResponse>(role));
        });

        if (result.IsSuccess && result.Value is RoleResponse response)
        {
            await _cacheService.RemoveByTag(CacheTags.Roles);
            _logger.LogInformation("Updated role {RoleId}.", response.Id);
        }

        return result;
    }

    public async Task<Result<UpdateRolesResponse>> UpdateRoles(UpdateRolesRequest request)
    {
        if (request.Roles is not { Count: > 0 })
        {
            return Result<UpdateRolesResponse>.ValidationError("At least one role is required.");
        }

        _logger.LogInformation("Bulk role update requested for {RoleCount} roles.", request.Roles.Count);

        Result<UpdateRolesResponse> result;
        try
        {
            result = await _unitOfWork.ExecuteWithStrategyAsync<Result<UpdateRolesResponse>>(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

                List<(UpdateRoleRequest Request, NormalizedRole Details)> requestedRoles = request.Roles.Select(x => (x, NormalizeRole(x))).ToList();
                string[] roleIds = requestedRoles.Select(x => x.Request.RoleId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                string[] names = requestedRoles.Select(x => x.Details.NormalizedName!).Distinct().ToArray();
                string[] codes = requestedRoles.Select(x => x.Details.Code).Distinct().ToArray();
                long[] typeIds = requestedRoles.Select(x => x.Request.RoleTypeId).Distinct().ToArray();

                List<ApplicationRole> roles = await _roleRepo.GetQueryable(x => roleIds.Contains(x.Id) || names.Contains(x.NormalizedName!) || codes.Contains(x.Code), tracking: true).ToListAsync();
                Dictionary<string, ApplicationRole> rolesById = roles.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);

                ILookup<string, string> ownersByName = roles.ToLookup(x => x.NormalizedName ?? string.Empty, x => x.Id, StringComparer.OrdinalIgnoreCase);
                ILookup<string, string> ownersByCode = roles.ToLookup(x => x.Code, x => x.Id, StringComparer.OrdinalIgnoreCase);

                IQueryable<RoleType> requestedTypes = _unitOfWork.GetRepository<RoleType>().GetQueryable(x => typeIds.Contains(x.Id), tracking: true);
                Dictionary<long, RoleType> roleTypes = await requestedTypes.ToDictionaryAsync(x => x.Id);

                string[] typeChanges = requestedRoles.Where(x => rolesById.TryGetValue(x.Request.RoleId, out ApplicationRole? role)
                    && roleTypes.TryGetValue(x.Request.RoleTypeId, out RoleType? type) && type.Active && type.Id != role.RoleTypeId)
                    .Select(x => rolesById[x.Request.RoleId].Id).Distinct().ToArray();

                HashSet<string> dependentRoles = typeChanges.Length == 0 ? [] : await GetDependentRoleIds(typeChanges).ToHashSetAsync();

                HashSet<string> processedRoleIds = new(StringComparer.OrdinalIgnoreCase);
                HashSet<string> updatedNames = new(StringComparer.OrdinalIgnoreCase);
                HashSet<string> updatedCodes = new(StringComparer.OrdinalIgnoreCase);

                List<ApplicationRole> rolesToUpdate = [];
                List<SkippedRoleResponse> skipped = [];

                foreach ((UpdateRoleRequest item, NormalizedRole details) in requestedRoles)
                {
                    roleTypes.TryGetValue(item.RoleTypeId, out RoleType? roleType);

                    string? reason;
                    bool duplicateRoleId = !processedRoleIds.Add(item.RoleId);
                    if (duplicateRoleId)
                    {
                        reason = "The role ID is repeated in the request.";
                    }
                    else if (!rolesById.TryGetValue(item.RoleId, out ApplicationRole? role))
                    {
                        reason = "The role does not exist.";
                    }
                    else if (role.IsSystemDefined || IsReservedRole(role.Name ?? string.Empty, role.Code) || IsReservedRole(details.Name, details.Code))
                    {
                        reason = "The role or requested name or code is reserved.";
                    }
                    else if (ownersByName[details.NormalizedName!].Any(x => x != role.Id) || ownersByCode[details.Code].Any(x => x != role.Id)
                        || updatedNames.Contains(details.NormalizedName!) || updatedCodes.Contains(details.Code))
                    {
                        reason = "A role with the same name or code already exists or was accepted in this batch.";
                    }
                    else
                    {
                        reason = GetRoleTypeError(item.RoleTypeId, roleType);
                        if (reason is null && role.RoleTypeId != roleType!.Id && dependentRoles.Contains(role.Id))
                        {
                            reason = "The role type cannot change while the role has users, organisation memberships or claims.";
                        }

                        if (reason is null)
                        {
                            ApplyRoleUpdate(role, item, details, roleType!);
                            role.ConcurrencyStamp = Guid.NewGuid().ToString();
                            rolesToUpdate.Add(role);
                            updatedNames.Add(details.NormalizedName!);
                            updatedCodes.Add(details.Code);
                            continue;
                        }
                    }

                    skipped.Add(new SkippedRoleResponse { Name = details.Name, Reason = reason });
                }

                if (rolesToUpdate.Count == 0)
                {
                    return Result<UpdateRolesResponse>.Success(new UpdateRolesResponse { Skipped = skipped });
                }

                await _roleRepo.UpdateRangeAsync(rolesToUpdate);
                List<RoleResponse> updated = _mapper.Map<List<RoleResponse>>(rolesToUpdate);
                await transaction.CommitAsync();

                return Result<UpdateRolesResponse>.Success(new UpdateRolesResponse { Updated = updated, Skipped = skipped });
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            result = Result<UpdateRolesResponse>.Conflict("One or more roles changed during the update.");
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 or 1205 })
        {
            result = Result<UpdateRolesResponse>.Conflict("A competing write prevented the bulk role update.");
        }

        if (result.Value is UpdateRolesResponse response)
        {
            if (response.UpdatedCount > 0)
            {
                await _cacheService.RemoveByTag(CacheTags.Roles);
            }

            _logger.LogInformation("Bulk role update updated {UpdatedCount} roles and skipped {SkippedCount}.", response.UpdatedCount, response.SkippedCount);
        }
        else
        {
            _logger.LogWarning("Bulk role update failed with {Status}.", result.Status);
        }

        return result;
    }

    public async Task<Result<bool>> DeleteRole(RoleIdRequest request)
    {
        _logger.LogInformation("Role deletion requested for {RoleId}.", request.RoleId);

        Result<bool> result;
        try
        {
            result = await _unitOfWork.ExecuteWithStrategyAsync<Result<bool>>(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

                string roleId = request.RoleId.ToLowerInvariant();

                ApplicationRole? role = await _roleRepo.GetSingleByAsync(x => x.Id == roleId, tracking: true);
                if (role is null)
                {
                    return Result<bool>.NotFound("The role does not exist.");
                }

                if (role.IsSystemDefined || IsReservedRole(role.Name ?? string.Empty, role.Code))
                {
                    return Result<bool>.Forbidden("The role is protected and cannot be deleted.");
                }

                if (await GetDependentRoleIds([role.Id]).AnyAsync())
                {
                    return Result<bool>.Conflict("The role cannot be deleted while it has users, organisation memberships or claims.");
                }

                IdentityResult deletion = await _roleManager.DeleteAsync(role);
                if (!deletion.Succeeded)
                {
                    if (deletion.Errors.Any(x => x.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
                    {
                        return Result<bool>.Conflict("The role changed during deletion.");
                    }

                    return Result<bool>.ValidationError("Role deletion failed.", new Dictionary<string, string[]> { ["Role"] = deletion.Errors.Select(x => x.Description).ToArray() });
                }

                await transaction.CommitAsync();
                return Result<bool>.Success(true);
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            result = Result<bool>.Conflict("The role changed during deletion.");
        }
        catch (Exception exception) when (exception is DbUpdateException or DbException || exception.InnerException is SqlException { Number: 1205 })
        {
            result = Result<bool>.Conflict("The role could not be deleted because a database write conflicted.");
        }

        if (result.IsSuccess)
        {
            await _cacheService.RemoveByTag(CacheTags.Roles);
            _logger.LogInformation("Deleted role {RoleId}.", request.RoleId);
        }
        else
        {
            _logger.LogWarning("Role deletion for {RoleId} returned {Status}.", request.RoleId, result.Status);
        }

        return result;
    }

    public async Task<Result<DeleteRolesResponse>> DeleteRoles(DeleteRolesRequest request)
    {
        if (request.RoleIds is not { Count: > 0 })
        {
            return Result<DeleteRolesResponse>.ValidationError("At least one role ID is required.");
        }

        _logger.LogInformation("Bulk role deletion requested for {RoleCount} roles.", request.RoleIds.Count);

        Result<DeleteRolesResponse> result;
        try
        {
            result = await _unitOfWork.ExecuteWithStrategyAsync<Result<DeleteRolesResponse>>(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

                string[] roleIds = request.RoleIds.Select(x => x.ToLowerInvariant()).Distinct().ToArray();

                IQueryable<ApplicationRole> roles = _roleRepo.GetQueryable(x => roleIds.Contains(x.Id), tracking: true);

                Dictionary<string, ApplicationRole> rolesById = await roles.ToDictionaryAsync(x => x.Id, StringComparer.OrdinalIgnoreCase);
                HashSet<string> dependentRoles = new(await GetDependentRoleIds(roleIds).ToListAsync(), StringComparer.OrdinalIgnoreCase);

                HashSet<string> processedRoleIds = new(StringComparer.OrdinalIgnoreCase);
                List<string> deletedRoleIds = [];
                List<SkippedRoleResponse> skipped = [];

                foreach (string roleId in request.RoleIds)
                {
                    rolesById.TryGetValue(roleId, out ApplicationRole? role);
                    string reason;

                    bool duplicateRoleId = !processedRoleIds.Add(roleId);
                    if (duplicateRoleId)
                    {
                        reason = "The role ID is repeated in the request.";
                    }
                    else if (role is null)
                    {
                        reason = "The role does not exist.";
                    }
                    else if (role.IsSystemDefined || IsReservedRole(role.Name ?? string.Empty, role.Code))
                    {
                        reason = "The role is protected and cannot be deleted.";
                    }
                    else if (dependentRoles.Contains(role.Id))
                    {
                        reason = "The role cannot be deleted while it has users, organisation memberships or claims.";
                    }
                    else
                    {
                        deletedRoleIds.Add(role.Id);
                        continue;
                    }

                    skipped.Add(new SkippedRoleResponse { RoleId = roleId, Name = role?.Name ?? string.Empty, Reason = reason });
                }

                if (deletedRoleIds.Count == 0)
                {
                    return Result<DeleteRolesResponse>.Success(new DeleteRolesResponse { Skipped = skipped });
                }

                int matchedRoleCount = await _roleRepo.DeleteRangeAsync(x => deletedRoleIds.Contains(x.Id));
                if (matchedRoleCount != deletedRoleIds.Count)
                {
                    return Result<DeleteRolesResponse>.Conflict("One or more roles changed during deletion.");
                }

                await transaction.CommitAsync();
                return Result<DeleteRolesResponse>.Success(new DeleteRolesResponse { DeletedRoleIds = deletedRoleIds, Skipped = skipped });
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            result = Result<DeleteRolesResponse>.Conflict("One or more roles changed during deletion.");
        }
        catch (Exception exception) when (exception is DbUpdateException or DbException || exception.InnerException is SqlException { Number: 1205 })
        {
            result = Result<DeleteRolesResponse>.Conflict("The role deletion batch conflicted with a database write.");
        }

        if (result.Value is DeleteRolesResponse response)
        {
            if (response.DeletedCount > 0)
            {
                await _cacheService.RemoveByTag(CacheTags.Roles);
            }

            _logger.LogInformation("Deleted {DeletedCount} roles and skipped {SkippedCount}.", response.DeletedCount, response.SkippedCount);
        }
        else
        {
            _logger.LogWarning("Bulk role deletion failed with {Status}.", result.Status);
        }

        return result;
    }


    public async Task<Result<bool>> ToggleRole(RoleIdRequest request)
    {
        _logger.LogInformation("Role toggle requested for {RoleId}.", request.RoleId);

        Result<bool> result;
        try
        {
            result = await _unitOfWork.ExecuteWithStrategyAsync<Result<bool>>(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
                string roleId = request.RoleId.ToLowerInvariant();
                ApplicationRole? role = await _roleRepo.GetSingleByAsync(x => x.Id == roleId, include: query => query.Include(x => x.RoleType), tracking: true);
                if (role is null)
                {
                    return Result<bool>.NotFound("The role does not exist.");
                }

                if (role.IsSystemDefined || IsReservedRole(role.Name ?? string.Empty, role.Code))
                {
                    return Result<bool>.Forbidden("The role is protected and cannot be toggled.");
                }

                if (!role.Active && !role.RoleType.Active)
                {
                    return Result<bool>.Conflict($"Role type '{role.RoleType.Name} ({role.RoleType.Code})' is inactive.");
                }

                if (role.Active && await GetRoleIdsWithActiveAssignments([role.Id]).AnyAsync())
                {
                    return Result<bool>.Conflict("The role cannot be deactivated while it has active users or organisation memberships.");
                }

                role.Active = !role.Active;
                IdentityResult update = await _roleManager.UpdateAsync(role);
                if (!update.Succeeded)
                {
                    if (update.Errors.Any(x => x.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
                    {
                        return Result<bool>.Conflict("The role changed during the toggle.");
                    }

                    return Result<bool>.ValidationError("Role toggle failed.", new Dictionary<string, string[]> { ["Role"] = update.Errors.Select(x => x.Description).ToArray() });
                }

                await transaction.CommitAsync();
                return Result<bool>.Success(role.Active);
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            result = Result<bool>.Conflict("The role changed during the toggle.");
        }
        catch (Exception exception) when (exception is DbUpdateException or DbException || exception.InnerException is SqlException { Number: 1205 })
        {
            result = Result<bool>.Conflict("A database write conflicted with the role toggle.");
        }

        if (result.IsSuccess)
        {
            await _cacheService.RemoveByTag(CacheTags.Roles);
            _logger.LogInformation("Toggled role {RoleId} to active status {Active}.", request.RoleId.ToLowerInvariant(), result.Value);
        }
        else
        {
            _logger.LogWarning("Role toggle for {RoleId} returned {Status}.", request.RoleId, result.Status);
        }

        return result;
    }

    public async Task<Result<ToggleRolesResponse>> ToggleRoles(ToggleRolesRequest request)
    {
        if (request.RoleIds is not { Count: > 0 })
        {
            return Result<ToggleRolesResponse>.ValidationError("At least one role ID is required.");
        }

        _logger.LogInformation("Bulk role toggle requested for {RoleCount} roles.", request.RoleIds.Count);

        Result<ToggleRolesResponse> result;
        try
        {
            result = await _unitOfWork.ExecuteWithStrategyAsync<Result<ToggleRolesResponse>>(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

                string[] roleIds = request.RoleIds.Select(x => x.ToLowerInvariant()).Distinct().ToArray();
                IQueryable<ApplicationRole> roles = _roleRepo.GetQueryable(x => roleIds.Contains(x.Id), include: query => query.Include(x => x.RoleType), tracking: true);

                Dictionary<string, ApplicationRole> rolesById = await roles.ToDictionaryAsync(x => x.Id, StringComparer.OrdinalIgnoreCase);
                string[] activeRoleIds = rolesById.Values.Where(x => x.Active).Select(x => x.Id).ToArray();
                HashSet<string> rolesWithActiveAssignments = new(StringComparer.OrdinalIgnoreCase);
                if (activeRoleIds.Length > 0)
                {
                    rolesWithActiveAssignments.UnionWith(await GetRoleIdsWithActiveAssignments(activeRoleIds).ToListAsync());
                }

                HashSet<string> processedRoleIds = new(StringComparer.OrdinalIgnoreCase);
                List<ApplicationRole> rolesToToggle = [];
                List<SkippedRoleResponse> skipped = [];
                foreach (string roleId in request.RoleIds)
                {
                    rolesById.TryGetValue(roleId, out ApplicationRole? role);
                    string reason;
                    bool duplicateRoleId = !processedRoleIds.Add(roleId);
                    if (duplicateRoleId)
                    {
                        reason = "The role ID is repeated in the request.";
                    }
                    else if (role is null)
                    {
                        reason = "The role does not exist.";
                    }
                    else if (role.IsSystemDefined || IsReservedRole(role.Name ?? string.Empty, role.Code))
                    {
                        reason = "The role is protected and cannot be toggled.";
                    }
                    else if (!role.Active && !role.RoleType.Active)
                    {
                        reason = $"Role type '{role.RoleType.Name} ({role.RoleType.Code})' is inactive.";
                    }
                    else if (role.Active && rolesWithActiveAssignments.Contains(role.Id))
                    {
                        reason = "The role cannot be deactivated while it has active users or organisation memberships.";
                    }
                    else
                    {
                        rolesToToggle.Add(role);
                        continue;
                    }

                    skipped.Add(new SkippedRoleResponse { RoleId = roleId, Name = role?.Name ?? string.Empty, Reason = reason });
                }

                if (rolesToToggle.Count == 0)
                {
                    return Result<ToggleRolesResponse>.Success(new ToggleRolesResponse { Skipped = skipped });
                }

                foreach (ApplicationRole role in rolesToToggle)
                {
                    role.Active = !role.Active;
                    role.ConcurrencyStamp = Guid.NewGuid().ToString();
                }

                await _roleRepo.UpdateRangeAsync(rolesToToggle);
                List<RoleResponse> toggled = _mapper.Map<List<RoleResponse>>(rolesToToggle);
                await transaction.CommitAsync();
                return Result<ToggleRolesResponse>.Success(new ToggleRolesResponse { Toggled = toggled, Skipped = skipped });
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            result = Result<ToggleRolesResponse>.Conflict("One or more roles changed during the toggle.");
        }
        catch (Exception exception) when (exception is DbUpdateException or DbException || exception.InnerException is SqlException { Number: 1205 })
        {
            result = Result<ToggleRolesResponse>.Conflict("A database write conflicted with the bulk role toggle.");
        }

        if (result.Value is ToggleRolesResponse response)
        {
            if (response.ToggledCount > 0)
            {
                await _cacheService.RemoveByTag(CacheTags.Roles);
            }

            _logger.LogInformation("Toggled {ToggledCount} roles and skipped {SkippedCount}.", response.ToggledCount, response.SkippedCount);
        }
        else
        {
            _logger.LogWarning("Bulk role toggle failed with {Status}.", result.Status);
        }

        return result;
    }

    public async Task<Result<bool>> AddUserToRole(AddUserToRoleRequest request)
    {
        return await WithRoleWriteLock(request.RoleId, async () =>
        {
            ApplicationUser? user = await _userManager.FindByIdAsync(request.UserId.ToLowerInvariant());
            if (user is null)
            {
                return Result<bool>.NotFound("The user does not exist.");
            }

            string roleId = request.RoleId.ToLowerInvariant();
            ApplicationRole? role = await _roleRepo.GetSingleByAsync(x => x.Id == roleId, include: query => query.Include(x => x.RoleType));
            if (role is null)
            {
                return Result<bool>.NotFound("The role does not exist.");
            }

            if (role.RoleType.Code == SeedingConstants.RoleTypes.OrganisationCode)
            {
                if (string.IsNullOrWhiteSpace(request.OrganisationId))
                {
                    return Result<bool>.ValidationError("An organisation ID is required for organisation roles.");
                }

                string organisationId = request.OrganisationId.ToLowerInvariant();
                if (!await _organisationRepo.AnyAsync(x => x.Id == organisationId))
                {
                    return Result<bool>.NotFound("The organisation does not exist.");
                }

                return await AssignMembership();

                async Task<Result<bool>> AssignMembership()
                {
                    OrganisationMembership? membership = await _membershipRepo.GetSingleByAsync(x => x.OrganisationId == organisationId && x.UserId == user.Id,
                        orderBy: query => query.OrderByDescending(x => x.Active).ThenByDescending(x => x.UpdatedAt).ThenBy(x => x.Id),
                        include: query => query.Include(x => x.Role), tracking: true);
                    if (membership is { Active: true } && membership.RoleId == role.Id)
                    {
                        return Result<bool>.Success(true);
                    }

                    if (!role.Active || !role.RoleType.Active)
                    {
                        return Result<bool>.Conflict("The role and its role type must both be active.");
                    }

                    bool replacingOwner = membership is { Active: true } && membership.Role.Code == SeedingConstants.Roles.OwnerCode && role.Code != SeedingConstants.Roles.OwnerCode;
                    if (replacingOwner && !_unitOfWork.HasActiveTransaction)
                    {
                        return await AssignWithinTransaction(AssignMembership);
                    }

                    if (replacingOwner && !await CanReplaceOwners(organisationId, 1))
                    {
                        return Result<bool>.Conflict("Owner replacement requires a serializable transaction and at least one remaining active Owner.");
                    }

                    if (membership is null)
                    {
                        await _membershipRepo.AddAsync(new OrganisationMembership { OrganisationId = organisationId, UserId = user.Id, RoleId = role.Id });
                    }
                    else
                    {
                        membership.RoleId = role.Id;
                        membership.Active = true;
                        await _membershipRepo.UpdateAsync(membership);
                    }

                    _logger.LogInformation("Saved organisation role {RoleId} for user {UserId} in organisation {OrganisationId}.", role.Id, user.Id, organisationId);
                    return Result<bool>.Success(true);
                }
            }


            if (role.RoleType.Code != SeedingConstants.RoleTypes.PlatformCode || request.OrganisationId is not null)
            {
                return Result<bool>.ValidationError("Platform assignments require a platform role without an organisation ID.");
            }

            if (string.IsNullOrWhiteSpace(role.Name))
            {
                return Result<bool>.Conflict("The role has no name for Identity assignment.");
            }

            if (await _userManager.IsInRoleAsync(user, role.Name))
            {
                return Result<bool>.Success(true);
            }

            if (!role.Active || !role.RoleType.Active)
            {
                return Result<bool>.Conflict("The role and its role type must both be active.");
            }

            IdentityResult assignment = await _userManager.AddToRoleAsync(user, role.Name);
            if (!assignment.Succeeded)
            {
                if (assignment.Errors.Any(x => x.Code == nameof(IdentityErrorDescriber.UserAlreadyInRole)))
                {
                    return Result<bool>.Success(true);
                }

                if (assignment.Errors.Any(x => x.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
                {
                    return Result<bool>.Conflict("The user changed during role assignment.");
                }

                return Result<bool>.ValidationError("Role assignment failed.", new Dictionary<string, string[]> { ["Role"] = assignment.Errors.Select(x => x.Description).ToArray() });
            }

            _logger.LogInformation("Saved assignment of role {RoleId} to user {UserId}.", role.Id, user.Id);
            return Result<bool>.Success(true);
        });
    }


    public async Task<Result<AddUsersToRoleResponse>> AddUsersToRole(AddUsersToRoleRequest request)
    {
        if (request.UserIds is not { Count: > 0 })
        {
            return Result<AddUsersToRoleResponse>.ValidationError("At least one user ID is required.");
        }

        return await WithRoleWriteLock(request.RoleId, async () =>
        {
            string roleId = request.RoleId.ToLowerInvariant();
            ApplicationRole? role = await _roleRepo.GetSingleByAsync(x => x.Id == roleId, include: query => query.Include(x => x.RoleType));
            if (role is null)
            {
                return Result<AddUsersToRoleResponse>.NotFound("The role does not exist.");
            }

            if (role.RoleType.Code == SeedingConstants.RoleTypes.OrganisationCode)
            {
                return await AddOrganisationRoles(request, role);
            }

            if (role.RoleType.Code != SeedingConstants.RoleTypes.PlatformCode || request.OrganisationId is not null)
            {
                return Result<AddUsersToRoleResponse>.ValidationError("Platform assignments require a platform role without an organisation ID.");
            }

            if (string.IsNullOrWhiteSpace(role.Name))
            {
                return Result<AddUsersToRoleResponse>.Conflict("The role has no name for Identity assignment.");
            }

            string[] userIds = request.UserIds.Select(x => x.ToLowerInvariant()).Distinct().ToArray();
            List<string> foundUserIds = await _userManager.Users.Where(x => userIds.Contains(x.Id)).Select(x => x.Id).ToListAsync();
            Dictionary<string, string> storedUserIds = foundUserIds.ToDictionary(x => x, StringComparer.OrdinalIgnoreCase);
            IQueryable<ApplicationUserRole> existingAssignments = _userRoleRepo.GetQueryable(x => x.RoleId == role.Id && userIds.Contains(x.UserId));
            HashSet<string> assignedUserIds = new(await existingAssignments.Select(x => x.UserId).ToListAsync(), StringComparer.OrdinalIgnoreCase);

            HashSet<string> processedUserIds = new(StringComparer.OrdinalIgnoreCase);
            List<ApplicationUserRole> newAssignments = [];
            List<string> alreadyAssignedUserIds = [];
            List<SkippedUserResponse> skipped = [];

            foreach (string userId in request.UserIds)
            {
                bool duplicateUserId = !processedUserIds.Add(userId);
                if (duplicateUserId)
                {
                    skipped.Add(new SkippedUserResponse { UserId = userId, Reason = "The user ID is repeated in the request." });
                    continue;
                }

                if (!storedUserIds.TryGetValue(userId, out string? storedUserId))
                {
                    skipped.Add(new SkippedUserResponse { UserId = userId, Reason = "The user does not exist." });
                    continue;
                }

                if (assignedUserIds.Contains(storedUserId))
                {
                    alreadyAssignedUserIds.Add(storedUserId);
                    continue;
                }

                newAssignments.Add(new ApplicationUserRole { UserId = storedUserId, RoleId = role.Id, Active = true });
            }

            if (newAssignments.Count > 0)
            {
                if (!role.Active || !role.RoleType.Active)
                {
                    return Result<AddUsersToRoleResponse>.Conflict("The role and its role type must both be active.");
                }

                try
                {
                    await _userRoleRepo.AddRangeAsync(newAssignments);
                }
                catch (DbUpdateException)
                {
                    _logger.LogWarning("A database write conflicted with the bulk assignment for role {RoleId}.", role.Id);
                    return Result<AddUsersToRoleResponse>.Conflict("The role assignments could not be saved.");
                }
            }

            List<string> addedUserIds = newAssignments.Select(x => x.UserId).ToList();
            _logger.LogInformation("Saved {AddedCount} assignments for role {RoleId}; {AlreadyAssignedCount} already existed and {SkippedCount} were skipped.",
                addedUserIds.Count, role.Id, alreadyAssignedUserIds.Count, skipped.Count);
            return Result<AddUsersToRoleResponse>.Success(new AddUsersToRoleResponse { AddedUserIds = addedUserIds, AlreadyAssignedUserIds = alreadyAssignedUserIds, Skipped = skipped });
        });
    }


    public async Task<Result<bool>> RemoveUserFromRole(RemoveUserFromRoleRequest request)
    {
        return await _unitOfWork.ExecuteWithStrategyAsync<Result<bool>>(async () =>
        {
            await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

            ApplicationUser? user = await _userManager.FindByIdAsync(request.UserId.ToLowerInvariant());
            if (user is null)
            {
                return Result<bool>.NotFound("The user does not exist.");
            }

            string oldRoleId = request.RoleId.ToLowerInvariant();
            string newRoleId = request.NewRoleId.ToLowerInvariant();
            List<ApplicationRole> roles = await _roleRepo.GetByAsync(x => x.Id == oldRoleId || x.Id == newRoleId, include: query => query.Include(x => x.RoleType));
            ApplicationRole? oldRole = roles.SingleOrDefault(x => string.Equals(x.Id, oldRoleId, StringComparison.OrdinalIgnoreCase));
            ApplicationRole? newRole = roles.SingleOrDefault(x => string.Equals(x.Id, newRoleId, StringComparison.OrdinalIgnoreCase));
            if (oldRole is null || newRole is null)
            {
                return Result<bool>.NotFound("The previous role or replacement role does not exist.");
            }

            if (oldRole.RoleTypeId != newRole.RoleTypeId)
            {
                return Result<bool>.ValidationError("Both roles must belong to the same role type.");
            }

            if (oldRole.RoleType.Code == SeedingConstants.RoleTypes.OrganisationCode)
            {
                if (string.IsNullOrWhiteSpace(request.OrganisationId))
                {
                    return Result<bool>.ValidationError("An organisation ID is required for organisation roles.");
                }

                string organisationId = request.OrganisationId.ToLowerInvariant();
                if (!await _organisationRepo.AnyAsync(x => x.Id == organisationId))
                {
                    return Result<bool>.NotFound("The organisation does not exist.");
                }

                OrganisationMembership? membership = await _membershipRepo.GetSingleByAsync(x => x.OrganisationId == organisationId && x.UserId == user.Id && x.Active, tracking: true);
                if (membership is null)
                {
                    return Result<bool>.NotFound("The active organisation membership does not exist.");
                }

                if (membership.RoleId == newRole.Id)
                {
                    return Result<bool>.Success(true);
                }

                if (membership.RoleId != oldRole.Id)
                {
                    return Result<bool>.Conflict("The membership does not have the previous role.");
                }

                if (!newRole.Active || !newRole.RoleType.Active)
                {
                    return Result<bool>.Conflict("The replacement role and its role type must both be active.");
                }

                if (oldRole.Code == SeedingConstants.Roles.OwnerCode && !await CanReplaceOwners(organisationId, 1))
                {
                    return Result<bool>.Conflict("The organisation must retain an active Owner.");
                }

                membership.RoleId = newRole.Id;
                await _membershipRepo.UpdateAsync(membership);
                await transaction.CommitAsync();
                return Result<bool>.Success(true);
            }

            if (oldRole.RoleType.Code != SeedingConstants.RoleTypes.PlatformCode || request.OrganisationId is not null)
            {
                return Result<bool>.ValidationError("Platform replacement requires platform roles without an organisation ID.");
            }

            if (string.IsNullOrWhiteSpace(oldRole.Name) || string.IsNullOrWhiteSpace(newRole.Name))
            {
                return Result<bool>.Conflict("Both roles must have a name for Identity assignment.");
            }

            bool hasOldRole = await _userManager.IsInRoleAsync(user, oldRole.Name);
            if (oldRoleId == newRoleId)
            {
                return hasOldRole ? Result<bool>.Success(true) : Result<bool>.Conflict("The user does not have the requested role.");
            }

            bool hasNewRole = await _userManager.IsInRoleAsync(user, newRole.Name);
            if (!hasOldRole)
            {
                return hasNewRole ? Result<bool>.Success(true) : Result<bool>.Conflict("The user has neither the previous role nor the replacement role.");
            }

            if (!newRole.Active || (!hasNewRole && !newRole.RoleType.Active))
            {
                return Result<bool>.Conflict("The replacement role and its role type must both be active.");
            }

            IdentityResult replacement = await _userManager.RemoveFromRoleAsync(user, oldRole.Name);
            if (replacement.Succeeded && !hasNewRole)
            {
                replacement = await _userManager.AddToRoleAsync(user, newRole.Name);
            }

            if (!replacement.Succeeded)
            {
                if (replacement.Errors.Any(x => x.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
                {
                    return Result<bool>.Conflict("The user changed during role replacement.");
                }

                return Result<bool>.ValidationError("Role replacement failed.", new Dictionary<string, string[]> { ["Role"] = replacement.Errors.Select(x => x.Description).ToArray() });
            }

            await transaction.CommitAsync();
            _logger.LogInformation("Replaced role {OldRoleId} with role {NewRoleId} for user {UserId}.", oldRole.Id, newRole.Id, user.Id);
            return Result<bool>.Success(true);
        });
    }


    public async Task<Result<RemoveUsersFromRoleResponse>> RemoveUsersFromRole(RemoveUsersFromRoleRequest request)
    {
        if (request.UserIds is not { Count: > 0 })
        {
            return Result<RemoveUsersFromRoleResponse>.ValidationError("At least one user ID is required.");
        }

        string oldRoleId = request.RoleId.ToLowerInvariant();
        string newRoleId = request.NewRoleId.ToLowerInvariant();
        if (oldRoleId == newRoleId)
        {
            return Result<RemoveUsersFromRoleResponse>.ValidationError("The previous role and replacement role must be different.");
        }

        return await _unitOfWork.ExecuteWithStrategyAsync<Result<RemoveUsersFromRoleResponse>>(async () =>
        {
            await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

            List<ApplicationRole> roles = await _roleRepo.GetByAsync(x => x.Id == oldRoleId || x.Id == newRoleId, include: query => query.Include(x => x.RoleType));
            ApplicationRole? oldRole = roles.SingleOrDefault(x => string.Equals(x.Id, oldRoleId, StringComparison.OrdinalIgnoreCase));
            ApplicationRole? newRole = roles.SingleOrDefault(x => string.Equals(x.Id, newRoleId, StringComparison.OrdinalIgnoreCase));
            if (oldRole is null || newRole is null)
            {
                return Result<RemoveUsersFromRoleResponse>.NotFound("The previous role or replacement role does not exist.");
            }

            string[] userIds = request.UserIds.Select(x => x.ToLowerInvariant()).Distinct().ToArray();
            List<string> foundUserIds = await _userManager.Users.Where(x => userIds.Contains(x.Id)).Select(x => x.Id).ToListAsync();
            Dictionary<string, string> storedUserIds = foundUserIds.ToDictionary(x => x, StringComparer.OrdinalIgnoreCase);

            if (oldRole.RoleTypeId != newRole.RoleTypeId)
            {
                return Result<RemoveUsersFromRoleResponse>.ValidationError("Both roles must belong to the same role type.");
            }

            if (oldRole.RoleType.Code == SeedingConstants.RoleTypes.OrganisationCode)
            {
                Result<RemoveUsersFromRoleResponse> result = await ReplaceOrganisationRoles(request, oldRole, newRole, storedUserIds);
                if (result.Value is { UpdatedCount: > 0 })
                {
                    await transaction.CommitAsync();
                }

                return result;
            }

            if (oldRole.RoleType.Code != SeedingConstants.RoleTypes.PlatformCode || request.OrganisationId is not null)
            {
                return Result<RemoveUsersFromRoleResponse>.ValidationError("Platform replacement requires platform roles without an organisation ID.");
            }

            IQueryable<ApplicationUserRole> existingAssignments = _userRoleRepo.GetQueryable(x => userIds.Contains(x.UserId) && (x.RoleId == oldRole.Id || x.RoleId == newRole.Id));
            List<(string UserId, string RoleId)> assignments = await existingAssignments.Select(x => new ValueTuple<string, string>(x.UserId, x.RoleId)).ToListAsync();
            HashSet<string> previousUserIds = new(assignments.Where(x => string.Equals(x.RoleId, oldRole.Id, StringComparison.OrdinalIgnoreCase)).Select(x => x.UserId), StringComparer.OrdinalIgnoreCase);
            HashSet<string> replacementUserIds = new(assignments.Where(x => string.Equals(x.RoleId, newRole.Id, StringComparison.OrdinalIgnoreCase)).Select(x => x.UserId), StringComparer.OrdinalIgnoreCase);

            HashSet<string> processedUserIds = new(StringComparer.OrdinalIgnoreCase);
            List<string> updatedUserIds = [];
            List<ApplicationUserRole> assignmentsToAdd = [];
            List<SkippedUserResponse> skipped = [];
            foreach (string userId in request.UserIds)
            {
                bool duplicateUserId = !processedUserIds.Add(userId);
                if (duplicateUserId)
                {
                    skipped.Add(new SkippedUserResponse { UserId = userId, Reason = "The user ID is repeated in the request." });
                    continue;
                }

                if (!storedUserIds.TryGetValue(userId, out string? storedUserId))
                {
                    skipped.Add(new SkippedUserResponse { UserId = userId, Reason = "The user does not exist." });
                    continue;
                }

                if (!previousUserIds.Contains(storedUserId))
                {
                    skipped.Add(new SkippedUserResponse { UserId = userId, Reason = "The user does not have the previous role." });
                    continue;
                }

                updatedUserIds.Add(storedUserId);
                if (!replacementUserIds.Contains(storedUserId))
                {
                    assignmentsToAdd.Add(new ApplicationUserRole { UserId = storedUserId, RoleId = newRole.Id, Active = true });
                }
            }

            if (updatedUserIds.Count == 0)
            {
                return Result<RemoveUsersFromRoleResponse>.Success(new RemoveUsersFromRoleResponse { Skipped = skipped });
            }

            if (assignmentsToAdd.Count > 0 && (!newRole.Active || !newRole.RoleType.Active))
            {
                return Result<RemoveUsersFromRoleResponse>.Conflict("The replacement role and its role type must both be active.");
            }

            int removedCount = await _userRoleRepo.DeleteRangeAsync(x => x.RoleId == oldRole.Id && updatedUserIds.Contains(x.UserId));
            if (removedCount != updatedUserIds.Count)
            {
                return Result<RemoveUsersFromRoleResponse>.Conflict("One or more previous role assignments changed during replacement.");
            }

            if (assignmentsToAdd.Count > 0)
            {
                await _userRoleRepo.AddRangeAsync(assignmentsToAdd);
            }

            await transaction.CommitAsync();
            _logger.LogInformation("Replaced role {OldRoleId} with role {NewRoleId} for {UpdatedCount} users and skipped {SkippedCount}.",
                oldRole.Id, newRole.Id, updatedUserIds.Count, skipped.Count);

            return Result<RemoveUsersFromRoleResponse>.Success(new RemoveUsersFromRoleResponse { UpdatedUserIds = updatedUserIds, Skipped = skipped });
        });
    }


    public async Task<Result<RoleResponse>> GetRoleByUserId(UserRequest request)
    {
        ApplicationUser? user = await _userManager.FindByIdAsync(request.UserId.ToLowerInvariant());
        if (user is null)
        {
            return Result<RoleResponse>.NotFound("The user does not exist.");
        }

        List<ApplicationUserRole> userRoles = await _userRoleRepo.GetByAsync(x => x.UserId == user.Id, take: 2, include: query => query.Include(x => x.Role).ThenInclude(x => x.RoleType));
        if (userRoles.Count == 0)
        {
            return Result<RoleResponse>.NotFound("The user has no assigned role.");
        }

        if (userRoles.Count > 1)
        {
            return Result<RoleResponse>.Conflict("The user has multiple assigned roles.");
        }

        return Result<RoleResponse>.Success(_mapper.Map<RoleResponse>(userRoles[0].Role));
    }

    public async Task<Result<List<RoleResponse>>> GetUserRoles(UserRequest request)
    {
        ApplicationUser? user = await _userManager.FindByIdAsync(request.UserId.ToLowerInvariant());
        if (user is null)
        {
            return Result<List<RoleResponse>>.NotFound("The user does not exist.");
        }

        List<ApplicationUserRole> userRoles = await _userRoleRepo.GetByAsync(x => x.UserId == user.Id, orderBy: query => query.OrderBy(x => x.RoleId), include: query => query.Include(x => x.Role).ThenInclude(x => x.RoleType));
        List<RoleResponse> roles = _mapper.Map<List<RoleResponse>>(userRoles.Select(x => x.Role));

        return Result<List<RoleResponse>>.Success(roles);
    }


    public async Task<Result<PagedResponse<RoleResponse>>> GetRoles(GetRoleRequest request)
    {
        IQueryable<RoleResponse> responseQuery = QueryRoles(request.Active, request.RoleTypeId, request.SearchTerm);
        Func<IQueryable<RoleResponse>, IOrderedQueryable<RoleResponse>> orderBy = request.OrderBy?.Trim().ToUpperInvariant() switch
        {
            null or "" or "NAME" => x => x.OrderBy(role => role.Name),
            "CODE" => x => x.OrderBy(role => role.Code),
            _ => throw new ArgumentException("Role sorting supports name and code.", nameof(request))
        };
        PagedList<RoleResponse> page = await responseQuery.GetPagedItems(request, x => x.Id, orderBy);
        return Result<PagedResponse<RoleResponse>>.Success(_mapper.Map<PagedResponse<RoleResponse>>(page));
    }


    public async Task<Result<CursorPagedResponse<RoleResponse>>> GetRolesByCursor(GetRolesCursorRequest request)
    {
        if (request.PageSize < AppConstants.Pagination.MinPageSize || request.PageSize > AppConstants.Pagination.MaxPageSize)
        {
            return Result<CursorPagedResponse<RoleResponse>>.ValidationError("The page size is outside the supported range.");
        }

        string sort = request.OrderBy?.Trim().ToUpperInvariant() ?? "NAME";
        if (sort is not ("NAME" or "CODE"))
        {
            return Result<CursorPagedResponse<RoleResponse>>.ValidationError("Role sorting supports name and code.");
        }

        if (request.RoleTypeId is <= 0)
        {
            return Result<CursorPagedResponse<RoleResponse>>.ValidationError("Provide a positive role type ID.");
        }

        string? search = string.IsNullOrWhiteSpace(request.SearchTerm) ? null : request.SearchTerm.Trim();
        IQueryable<RoleResponse> query = QueryRoles(request.Active, request.RoleTypeId, search);
        bool byName = sort == "NAME";
        if (request.Cursor is not null)
        {
            RoleCursor? cursor;
            try
            {
                cursor = JsonSerializer.Deserialize<RoleCursor>(_roleCursorProtector.Unprotect(request.Cursor));
            }
            catch (Exception exception) when (exception is CryptographicException or JsonException or FormatException)
            {
                return Result<CursorPagedResponse<RoleResponse>>.ValidationError("The cursor is invalid.");
            }

            if (cursor is null || cursor.Sort != sort || cursor.Descending != request.Descending
                || cursor.Active != request.Active || cursor.RoleTypeId != request.RoleTypeId || cursor.Search != search)
            {
                return Result<CursorPagedResponse<RoleResponse>>.ValidationError("The cursor does not match the requested filters and sorting.");
            }

            string value = cursor.Value;
            string id = cursor.Id;
            if (byName)
            {
                query = request.Descending
                    ? query.Where(x => string.Compare(x.Name, value) < 0 || (x.Name == value && string.Compare(x.Id, id) < 0))
                    : query.Where(x => string.Compare(x.Name, value) > 0 || (x.Name == value && string.Compare(x.Id, id) > 0));
            }
            else
            {
                query = request.Descending
                    ? query.Where(x => string.Compare(x.Code, value) < 0 || (x.Code == value && string.Compare(x.Id, id) < 0))
                    : query.Where(x => string.Compare(x.Code, value) > 0 || (x.Code == value && string.Compare(x.Id, id) > 0));
            }
        }

        IOrderedQueryable<RoleResponse> sorted = request.Descending
            ? (byName ? query.OrderByDescending(x => x.Name) : query.OrderByDescending(x => x.Code)).ThenByDescending(x => x.Id)
            : (byName ? query.OrderBy(x => x.Name) : query.OrderBy(x => x.Code)).ThenBy(x => x.Id);
        List<RoleResponse> items = await sorted.Take(request.PageSize + 1).ToListAsync();
        string? nextCursor = null;
        if (items.Count > request.PageSize)
        {
            items.RemoveAt(request.PageSize);
            RoleResponse last = items[^1];
            RoleCursor state = new(sort, request.Descending, request.Active, request.RoleTypeId, search, byName ? last.Name : last.Code, last.Id);
            nextCursor = _roleCursorProtector.Protect(JsonSerializer.Serialize(state));
        }

        return Result<CursorPagedResponse<RoleResponse>>.Success(new CursorPagedResponse<RoleResponse> { Items = items, NextCursor = nextCursor });
    }

    private sealed record RoleCursor(string Sort, bool Descending, bool? Active, long? RoleTypeId, string? Search, string Value, string Id);

    private IQueryable<RoleResponse> QueryRoles(bool? activeFilter, long? roleTypeFilter, string? search)
    {
        IQueryable<ApplicationRole> roles = _roleRepo.GetQueryable();
        if (activeFilter is bool active)
        {
            roles = roles.Where(x => x.Active == active);
        }

        if (roleTypeFilter is long roleTypeId)
        {
            roles = roles.Where(x => x.RoleTypeId == roleTypeId);
        }


        if (!string.IsNullOrWhiteSpace(search))
        {
            string searchTerm = search.Trim();
            roles = roles.Where(x => x.Name != null && x.Name.Contains(searchTerm));
        }

        return roles.Select(x => new RoleResponse
        {
            Id = x.Id,
            Name = x.Name ?? string.Empty,
            Code = x.Code,
            Description = x.Description,
            RoleTypeId = x.RoleTypeId,
            RoleTypeCode = x.RoleType.Code,
            Active = x.Active,
            IsSystemDefined = x.IsSystemDefined,
            ClaimCount = x.RoleClaims.LongCount(),
            UserCount = x.UserRoles.LongCount()
        });
    }

    public async Task<Result<List<RoleResponse>>> GetRoles()
    {
        IQueryable<RoleResponse> roles = _roleRepo.GetQueryable().Select(x => new RoleResponse
        {
            Id = x.Id,
            Name = x.Name ?? string.Empty,
            Code = x.Code,
            Description = x.Description,
            RoleTypeId = x.RoleTypeId,
            RoleTypeCode = x.RoleType.Code,
            Active = x.Active,
            IsSystemDefined = x.IsSystemDefined,
            ClaimCount = x.RoleClaims.LongCount(),
            UserCount = x.UserRoles.LongCount()
        });

        List<RoleResponse> responses = await roles.OrderBy(x => x.Name).ToListAsync();
        return Result<List<RoleResponse>>.Success(responses);
    }


    public async Task<Result<List<MenuClaimsResponse>>> GetRoleClaims(RoleIdRequest request)
    {
        string roleId = request.RoleId.ToLowerInvariant();

        ApplicationRole? role = await _roleRepo.GetQueryable(x => x.Id == roleId).Include(x => x.RoleType)
            .Include(x => x.RoleClaims.Where(claim => claim.Active && claim.ClaimType == SeedingConstants.Administration.ClaimType && claim.ClaimValue != null)).SingleOrDefaultAsync();
        if (role is null || !role.Active || !role.RoleType.Active)
        {
            return Result<List<MenuClaimsResponse>>.NotFound("The active role does not exist.");
        }

        ILookup<string, string?>? platformClaims = null;

        IQueryable<MenuClaim> menuClaims = _menuRepo.GetQueryable(x => x.Active).SelectMany(x => x.MenuClaims)
            .Where(x => x.Active && x.RoleTypeId == role.RoleTypeId);

        if (role.RoleType.Code == SeedingConstants.RoleTypes.OrganisationCode)
        {
            if (!Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationKey))
            {
                return Result<List<MenuClaimsResponse>>.ValidationError("Provide an organisation ID in hyphenated GUID format.");
            }

            string organisationId = organisationKey.ToString();
            if (!await _organisationRepo.GetQueryable(x => x.Id == organisationId && x.Active).AnyAsync())
            {
                return Result<List<MenuClaimsResponse>>.NotFound("The active organisation does not exist.");
            }

            IQueryable<string> grantedClaims = _organisationRolePermissionRepo.GetQueryable(x => x.OrganisationId == organisationId && x.RoleId == roleId
                && x.Active && x.Permission.Active && x.Permission.RoleTypeId == role.RoleTypeId).Select(x => x.Permission.ClaimValue);
            menuClaims = menuClaims.Where(x => grantedClaims.Contains(x.ClaimValue));
        }
        else if (role.RoleType.Code == SeedingConstants.RoleTypes.PlatformCode && request.OrganisationId is null)
        {
            platformClaims = role.RoleClaims.ToLookup(x => x.ClaimValue!, x => x.MenuId, StringComparer.OrdinalIgnoreCase);
            string[] claimValues = platformClaims.Select(x => x.Key).ToArray();
            if (claimValues.Length == 0)
            {
                return Result<List<MenuClaimsResponse>>.Success([]);
            }

            menuClaims = menuClaims.Where(x => claimValues.Contains(x.ClaimValue));
        }
        else
        {
            return Result<List<MenuClaimsResponse>>.ValidationError("Platform role claims require a Platform role without an organisation.");
        }

        List<(string MenuId, string Menu, string Claim)> claims = await menuClaims
            .OrderBy(x => x.Menu.OrderId).ThenBy(x => x.MenuId).ThenBy(x => x.ClaimValue)
            .Select(x => new ValueTuple<string, string, string>(x.MenuId, x.Menu.Name, x.ClaimValue)).ToListAsync();

        List<MenuClaimsResponse> menus = claims.Where(x => platformClaims is null || platformClaims[x.Claim].Any(menuId => menuId == null || menuId == x.MenuId))
            .GroupBy(x => (x.MenuId, x.Menu)).Select(x => new MenuClaimsResponse
        {
            MenuId = x.Key.MenuId,
            Menu = x.Key.Menu,
            Claims = x.Select(claim => claim.Claim).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        }).ToList();

        return Result<List<MenuClaimsResponse>>.Success(menus);
    }

    public async Task<Result<List<string>>> GetUserClaims(GetUserClaimsRequest request)
    {
        if (!Guid.TryParseExact(request.UserId, "D", out Guid userKey))
        {
            return Result<List<string>>.ValidationError("Provide a user ID in hyphenated GUID format.");
        }

        ApplicationUser? user = await _userManager.FindByIdAsync(userKey.ToString());
        if (user is null)
        {
            return Result<List<string>>.NotFound("The user does not exist.");
        }

        if (!user.Active)
        {
            return Result<List<string>>.ValidationError("The user is inactive.");
        }

        RoleType? roleType = await _unitOfWork.GetRepository<RoleType>().GetQueryable(x => x.Id == request.RoleTypeId).SingleOrDefaultAsync();
        if (roleType is null)
        {
            return Result<List<string>>.NotFound("The role type does not exist.");
        }

        if (!roleType.Active)
        {
            return Result<List<string>>.ValidationError("The role type is inactive.");
        }

        if (roleType.Code == SeedingConstants.RoleTypes.PlatformCode)
        {
            if (request.OrganisationId is not null)
            {
                return Result<List<string>>.ValidationError("An organisation ID cannot be supplied for Platform users.");
            }

            List<string> claims = await _unitOfWork.GetRepository<ApplicationUserClaim>().GetQueryable(x => x.UserId == user.Id
                && x.Active && x.ClaimType == SeedingConstants.Administration.ClaimType && x.ClaimValue != null)
                .Select(x => x.ClaimValue!).ToListAsync();

            return Result<List<string>>.Success(claims.Distinct(StringComparer.OrdinalIgnoreCase).ToList());
        }

        if (roleType.Code != SeedingConstants.RoleTypes.OrganisationCode)
        {
            return Result<List<string>>.ValidationError("The role type does not support direct user claims.");
        }

        if (string.IsNullOrWhiteSpace(request.OrganisationId))
        {
            return Result<List<string>>.ValidationError("An organisation ID is required for Organisation users.");
        }

        if (!Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationKey))
        {
            return Result<List<string>>.ValidationError("Provide an organisation ID in hyphenated GUID format.");
        }

        string organisationId = organisationKey.ToString();
        Organisation? organisation = await _organisationRepo.GetQueryable(x => x.Id == organisationId).SingleOrDefaultAsync();
        if (organisation is null)
        {
            return Result<List<string>>.NotFound("The organisation does not exist.");
        }

        if (!organisation.Active)
        {
            return Result<List<string>>.ValidationError("The organisation is inactive.");
        }

        OrganisationMembership? membership = await _membershipRepo.GetQueryable(x => x.OrganisationId == organisationId && x.UserId == user.Id)
            .OrderByDescending(x => x.Active).ThenBy(x => x.Id).FirstOrDefaultAsync();
        if (membership is null)
        {
            return Result<List<string>>.NotFound("The user does not have a membership in the specified organisation.");
        }

        if (!membership.Active)
        {
            return Result<List<string>>.ValidationError("The organisation membership is inactive.");
        }

        List<string> permissions = await _unitOfWork.GetRepository<OrganisationUserClaim>().GetQueryable(x => x.Active
            && x.OrganisationMembershipId == membership.Id && x.OrganisationMembership.Active
            && x.OrganisationMembership.OrganisationId == organisationId && x.OrganisationMembership.UserId == user.Id
            && x.Permission.Active && x.Permission.RoleTypeId == roleType.Id)
            .Select(x => x.Permission.ClaimValue).Distinct().ToListAsync();

        return Result<List<string>>.Success(permissions);
    }

    public async Task<Result<bool>> UpdateRoleClaims(UpdateRoleClaimsRequest request)
    {
        try
        {
            Result<bool> result = await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
                Result<bool> staged = await StageRoleClaims(request);
                if (!staged.IsSuccess)
                {
                    return staged;
                }

                if (staged.Value)
                {
                    await _unitOfWork.SaveChangesAsync();
                }

                await transaction.CommitAsync();
                return staged;
            });

            if (result.IsSuccess && result.Value)
            {
                await _cacheService.RemoveByTag(CacheTags.Roles);
                _logger.LogInformation("Updated claims for role {RoleId} in organisation {OrganisationId}.", request.RoleId, request.OrganisationId);
            }

            return result.IsSuccess ? Result<bool>.Success(true) : result;
        }
        catch (Exception exception) when (IsRoleClaimWriteConflict(exception))
        {
            return Result<bool>.Conflict("Role claims changed concurrently. Retry the request.");
        }
    }

    public async Task<Result<List<MenuClaimsResponse>>> GetAllClaims()
    {
        List<Menu> menus = await _menuRepo.GetQueryable(x => x.Active)
            .Include(x => x.MenuClaims.Where(claim => claim.Active))
            .OrderBy(x => x.OrderId)
            .ToListAsync();

        List<MenuClaimsResponse> response = menus
            .Where(x => x.MenuClaims.Count > 0)
            .Select(menu => new MenuClaimsResponse
            {
                MenuId = menu.Id,
                Menu = menu.Name,
                Claims = menu.MenuClaims
                    .Select(claim => claim.ClaimValue)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(claim => claim)
                    .ToList()
            })
            .ToList();

        return Result<List<MenuClaimsResponse>>.Success(response);
    }

    public async Task<Result<List<AllUserMenuClaimsResponse>>> GetAllClaims(UserRequest request)
    {
        if (!Guid.TryParseExact(request.UserId, "D", out Guid userKey))
        {
            return Result<List<AllUserMenuClaimsResponse>>.ValidationError("Provide a user ID in hyphenated GUID format.");
        }

        string userId = userKey.ToString();

        ApplicationUser? user = await _userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return Result<List<AllUserMenuClaimsResponse>>.NotFound("The user does not exist.");
        }

        if (!user.Active)
        {
            return Result<List<AllUserMenuClaimsResponse>>.ValidationError("The user is inactive.");
        }

        if (request.OrganisationId is not null && string.IsNullOrWhiteSpace(request.OrganisationId))
        {
            return Result<List<AllUserMenuClaimsResponse>>.ValidationError("Provide a valid organisation ID.");
        }

        bool isOrganisation = request.OrganisationId is not null;
        string roleTypeCode = isOrganisation ? SeedingConstants.RoleTypes.OrganisationCode : SeedingConstants.RoleTypes.PlatformCode;

        RoleType? roleType = await _unitOfWork.GetRepository<RoleType>().GetQueryable(x => x.Code == roleTypeCode).SingleOrDefaultAsync();
        if (roleType is null)
        {
            return Result<List<AllUserMenuClaimsResponse>>.NotFound("The role type does not exist.");
        }

        if (!roleType.Active)
        {
            return Result<List<AllUserMenuClaimsResponse>>.ValidationError("The role type is inactive.");
        }

        string? organisationId = null;
        List<ClaimMenuResponse> allClaims = [];

        if (isOrganisation)
        {
            if (!Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationKey))
            {
                return Result<List<AllUserMenuClaimsResponse>>.ValidationError("Provide an organisation ID in hyphenated GUID format.");
            }

            organisationId = organisationKey.ToString();

            Organisation? organisation = await _organisationRepo.GetQueryable(x => x.Id == organisationId).SingleOrDefaultAsync();
            if (organisation is null)
            {
                return Result<List<AllUserMenuClaimsResponse>>.NotFound("The organisation does not exist.");
            }

            if (!organisation.Active)
            {
                return Result<List<AllUserMenuClaimsResponse>>.ValidationError("The organisation is inactive.");
            }

            OrganisationMembership? membership = await _membershipRepo.GetQueryable(x => x.UserId == userId && x.OrganisationId == organisationId)
                .Include(x => x.Role).OrderByDescending(x => x.Active).ThenBy(x => x.Id).FirstOrDefaultAsync();

            if (membership is null)
            {
                return Result<List<AllUserMenuClaimsResponse>>.NotFound("The user does not have a membership in the specified organisation.");
            }

            if (!membership.Active)
            {
                return Result<List<AllUserMenuClaimsResponse>>.ValidationError("The organisation membership is inactive.");
            }

            if (membership.Role is null)
            {
                return Result<List<AllUserMenuClaimsResponse>>.NotFound("The membership role does not exist.");
            }

            if (!membership.Role.Active)
            {
                return Result<List<AllUserMenuClaimsResponse>>.ValidationError("The membership role is inactive.");
            }

            if (membership.Role.RoleTypeId != roleType.Id)
            {
                return Result<List<AllUserMenuClaimsResponse>>.ValidationError("The membership role does not belong to the Organisation role type.");
            }

            List<string> roleClaims = await _organisationRolePermissionRepo.GetQueryable(x => x.OrganisationId == organisationId
                && x.RoleId == membership.RoleId && x.Active && x.Permission.Active && x.Permission.RoleTypeId == roleType.Id)
                .Select(x => x.Permission.ClaimValue).ToListAsync();

            List<string> userClaims = await _organisationUserPermissionRepo.GetQueryable(x => x.OrganisationMembershipId == membership.Id
                && x.Active && x.Permission.Active && x.Permission.RoleTypeId == roleType.Id)
                .Select(x => x.Permission.ClaimValue).ToListAsync();

            allClaims = roleClaims.Concat(userClaims).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(x => new ClaimMenuResponse { Claim = x, MenuId = null }).ToList();
        }
        else
        {
            List<string> roleIds = await _userRoleRepo.GetQueryable(x => x.UserId == userId && x.Active && x.Role.Active
                && x.Role.RoleTypeId == roleType.Id && x.Role.RoleType.Active).Select(x => x.RoleId).ToListAsync();

            List<ClaimMenuResponse> roleClaims = await _roleClaimRepo.GetQueryable(x => roleIds.Contains(x.RoleId) && x.Active
                && x.ClaimType == SeedingConstants.Administration.ClaimType && x.ClaimValue != null)
                .Select(x => new ClaimMenuResponse
                {
                    MenuId = x.MenuId,
                    Claim = x.ClaimValue!
                }).ToListAsync();

            List<ClaimMenuResponse> userClaims = await _userClaimRepo.GetQueryable(x => x.UserId == userId && x.Active
                && x.ClaimType == SeedingConstants.Administration.ClaimType && x.ClaimValue != null)
                .Select(x => new ClaimMenuResponse
                {
                    MenuId = x.MenuId,
                    Claim = x.ClaimValue!
                }).ToListAsync();

            allClaims = userClaims.Concat(roleClaims)
                .DistinctBy(x => (x.MenuId, x.Claim.ToUpperInvariant())).ToList();
        }

        List<UserClaimBlacklist> blacklist = await _userClaimBlacklistRepo.GetQueryable(x => x.UserId == userId && x.OrganisationId == organisationId && x.Active).ToListAsync();

        List<Menu> menus = await _menuRepo.GetQueryable(x => x.Active)
            .Include(x => x.MenuClaims.Where(claim => claim.Active && claim.RoleTypeId == roleType.Id))
            .OrderBy(x => x.OrderId).ToListAsync();

        List<AllUserMenuClaimsResponse> response = [];

        foreach (Menu menu in menus)
        {
            List<ClaimBlackListResponse> claims = [];

            foreach (MenuClaim menuClaim in menu.MenuClaims)
            {
                string claimValue = menuClaim.ClaimValue;

                bool assigned = allClaims.Any(x => string.Equals(x.Claim, claimValue, StringComparison.OrdinalIgnoreCase)
                    && (x.MenuId == null || x.MenuId == menu.Id));

                if (!assigned)
                {
                    continue;
                }

                if (claims.Any(x => string.Equals(x.Claim, claimValue, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                bool blackListed = blacklist.Any(x => string.Equals(x.Claim, claimValue, StringComparison.OrdinalIgnoreCase)
                    && (x.MenuId == null || x.MenuId == menu.Id));

                claims.Add(new ClaimBlackListResponse
                {
                    Claim = claimValue,
                    BlackListed = blackListed
                });
            }

            if (claims.Count > 0)
            {
                response.Add(new AllUserMenuClaimsResponse
                {
                    MenuId = menu.Id,
                    Menu = menu.Name,
                    Claims = claims
                });
            }
        }

        return Result<List<AllUserMenuClaimsResponse>>.Success(response);
    }

    public async Task<Result<List<PermissionResponse>>> GetPermissions(GetPermissionRequest request)
    {
        // Validate the role type when a filter is provided.
        if (request.RoleTypeId.HasValue)
        {
            RoleType? roleType = await _unitOfWork.GetRepository<RoleType>().GetQueryable(x => x.Id == request.RoleTypeId.Value).SingleOrDefaultAsync();
            if (roleType is null)
            {
                return Result<List<PermissionResponse>>.NotFound("The role type does not exist.");
            }

            if (!roleType.Active)
            {
                return Result<List<PermissionResponse>>.ValidationError("The role type is inactive.");
            }
        }

        // Retrieve permissions using the optional role type and active filters.
        List<PermissionResponse> permissions = await _unitOfWork.GetRepository<Permission>().GetQueryable(x => (!request.RoleTypeId.HasValue || x.RoleTypeId == request.RoleTypeId.Value)
            && (!request.Active.HasValue || x.Active == request.Active.Value))
            .OrderBy(x => x.Name)
            .Select(x => new PermissionResponse
            {
                Id = x.Id,
                Name = x.Name,
                ClaimValue = x.ClaimValue,
                Active = x.Active
            }).ToListAsync();

        return Result<List<PermissionResponse>>.Success(permissions);
    }

    public async Task<Result<bool>> UpdateUserClaims(EditClaimsRequest request)
    {
        try
        {
            Result<bool> result = await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                await using IUnitOfWorkTransaction transaction =
                    await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

                Result<bool> staged = await AddUserClaims(request);
                if (!staged.IsSuccess)
                {
                    return staged;
                }

                await transaction.CommitAsync();

                return staged;
            });

            if (result.IsSuccess && result.Value)
            {
                await _cacheService.RemoveByTag(CacheTags.Roles);

                _logger.LogInformation(
                    "Updated user claims for user {UserId} in organisation {OrganisationId}.",
                    request.UserId, request.OrganisationId);
            }

            return result;
        }
        catch (Exception exception) when (IsRoleClaimWriteConflict(exception))
        {
            return Result<bool>.Conflict("User claims changed concurrently. Retry the request.");
        }
    }
        
    public async Task<Result<bool>> UpdateUserClaims(UpdateClaimsRequest request)
    {
        try
        {
            Result<bool> result = await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
                                
                if (!Guid.TryParseExact(request.UserId, "D", out Guid userKey))
                {
                    return Result<bool>.ValidationError("Provide a user ID in hyphenated GUID format.");
                }

                string userId = userKey.ToString();
                                
                ApplicationUser? user = await _userManager.FindByIdAsync(userId);
                if (user is null)
                {
                    return Result<bool>.NotFound("The user does not exist.");
                }

                if (!user.Active)
                {
                    return Result<bool>.ValidationError("The user is inactive.");
                }

                if (request.Menus is null)
                {
                    return Result<bool>.ValidationError("Provide a menu list.");
                }

                if (request.OrganisationId is not null && string.IsNullOrWhiteSpace(request.OrganisationId))
                {
                    return Result<bool>.ValidationError("Provide a valid organisation ID.");
                }

                // Determine whether the request is for Platform or Organisation claims.
                bool isOrganisation = request.OrganisationId is not null;

                string roleTypeCode = isOrganisation
                    ? SeedingConstants.RoleTypes.OrganisationCode
                    : SeedingConstants.RoleTypes.PlatformCode;

                // Get the appropriate role type.
                RoleType? roleType = await _unitOfWork.GetRepository<RoleType>().GetQueryable(x => x.Code == roleTypeCode).SingleOrDefaultAsync();
                if (roleType is null)
                {
                    return Result<bool>.NotFound("The role type does not exist.");
                }

                if (!roleType.Active)
                {
                    return Result<bool>.ValidationError("The role type is inactive.");
                }

                string? organisationId = null;
                string organisationMembershipId = string.Empty;

                if (isOrganisation)
                {
                    // Validate the Organisation ID.
                    if (!Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationKey))
                    {
                        return Result<bool>.ValidationError("Provide an organisation ID in hyphenated GUID format.");
                    }

                    organisationId = organisationKey.ToString();

                    // Get the Organisation and verify that it is active.
                    Organisation? organisation = await _organisationRepo.GetQueryable(x => x.Id == organisationId).SingleOrDefaultAsync();
                    if (organisation is null)
                    {
                        return Result<bool>.NotFound("The organisation does not exist.");
                    }

                    if (!organisation.Active)
                    {
                        return Result<bool>.ValidationError("The organisation is inactive.");
                    }

                    // Verify that the user belongs to the Organisation.
                    OrganisationMembership? membership = await _membershipRepo.GetQueryable(x => x.UserId == userId && x.OrganisationId == organisationId).OrderByDescending(x => x.Active).ThenBy(x => x.Id).FirstOrDefaultAsync();
                    if (membership is null)
                    {
                        return Result<bool>.NotFound("The user does not have a membership in the specified organisation.");
                    }

                    if (!membership.Active)
                    {
                        return Result<bool>.ValidationError("The organisation membership is inactive.");
                    }

                    // Validate the role assigned to the Organisation membership.
                    ApplicationRole? membershipRole = await _roleRepo.GetQueryable(x => x.Id == membership.RoleId).SingleOrDefaultAsync();
                    if (membershipRole is null)
                    {
                        return Result<bool>.NotFound("The membership role does not exist.");
                    }

                    if (!membershipRole.Active)
                    {
                        return Result<bool>.ValidationError("The membership role is inactive.");
                    }

                    if (membershipRole.RoleTypeId != roleType.Id)
                    {
                        return Result<bool>.ValidationError("The membership role does not belong to the Organisation role type.");
                    }

                    organisationMembershipId = membership.Id;
                }

                // Validate the menu IDs and claim values.
                List<MenuClaimRequest> requestedMenus = request.Menus.ToList();
                List<string> menuIds = [];

                foreach (MenuClaimRequest requestedMenu in requestedMenus)
                {
                    if (requestedMenu is null || !Guid.TryParseExact(requestedMenu.MenuId, "D", out Guid menuKey))
                    {
                        return Result<bool>.ValidationError("Provide a menu ID in hyphenated GUID format.");
                    }

                    if (requestedMenu.Claims is null)
                    {
                        return Result<bool>.ValidationError($"Provide a claim list for menu '{requestedMenu.MenuId}'.");
                    }

                    string menuId = menuKey.ToString();

                    if (!menuIds.Contains(menuId))
                    {
                        menuIds.Add(menuId);
                    }

                    foreach (string value in requestedMenu.Claims)
                    {
                        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > 128 || value.Any(char.IsControl))
                        {
                            return Result<bool>.ValidationError(
                                "Provide a claim value of at most 128 characters with no control characters.");
                        }
                    }
                }

                // Get all requested menus and their claims.
                List<Menu> menus = await _menuRepo.GetQueryable(x => menuIds.Contains(x.Id)).Include(x => x.MenuClaims).ToListAsync();

                // Get claims from the request.
                List<ClaimMenuResponse> requestClaims = [];

                foreach (MenuClaimRequest requestedMenu in requestedMenus)
                {
                    string menuId = Guid.Parse(requestedMenu.MenuId).ToString();

                    Menu? menu = menus.FirstOrDefault(x => x.Id == menuId);
                    if (menu is null)
                    {
                        return Result<bool>.NotFound($"The menu '{menuId}' does not exist.");
                    }

                    if (!menu.Active)
                    {
                        return Result<bool>.ValidationError($"The menu '{menuId}' is inactive.");
                    }

                    foreach (string value in requestedMenu.Claims)
                    {
                        string claimValue = value.Trim();

                        // Verify that the claim belongs to this menu and role type.
                        MenuClaim? menuClaim = menu.MenuClaims.FirstOrDefault(x => x.RoleTypeId == roleType.Id && string.Equals(x.ClaimValue, claimValue, StringComparison.OrdinalIgnoreCase));

                        if (menuClaim is null)
                        {
                            return Result<bool>.ValidationError($"The claim '{claimValue}' is not associated with menu '{menuId}' for the specified role type.");
                        }

                        if (!menuClaim.Active)
                        {
                            return Result<bool>.ValidationError($"The menu claim '{claimValue}' is inactive.");
                        }

                        // Avoid duplicate claims for the same menu.
                        bool alreadyAdded = requestClaims.Any(x => x.MenuId == menuId && string.Equals(x.Claim, claimValue, StringComparison.OrdinalIgnoreCase));

                        if (!alreadyAdded)
                        {
                            requestClaims.Add(new ClaimMenuResponse
                            {
                                MenuId = menuId,
                                Claim = claimValue
                            });
                        }
                    }
                }

                // Get the user's blacklist records for the selected context.
                // A requested claim should not remain blacklisted after it is added.
                List<UserClaimBlacklist> roleBlackList = await _userClaimBlacklistRepo.GetQueryable(x => x.UserId == userId && x.OrganisationId == organisationId && x.Active,
                    tracking: true).ToListAsync();

                // Find matching menu-specific claims to remove from the blacklist.
                List<UserClaimBlacklist> claimsToRemoveFromBlackList = roleBlackList.Where(blacklisted => blacklisted.MenuId is not null && requestClaims.Any(rc => rc.MenuId == blacklisted.MenuId
                        && string.Equals(rc.Claim, blacklisted.Claim, StringComparison.OrdinalIgnoreCase))).ToList();
                                
                bool hasGlobalBlackList = roleBlackList.Any(blacklisted => blacklisted.MenuId is null && requestClaims.Any(rc => string.Equals(rc.Claim, blacklisted.Claim, StringComparison.OrdinalIgnoreCase)));

                if (hasGlobalBlackList)
                {
                    return Result<bool>.Conflict("A requested claim has a global blacklist restriction. Use the full user-claims update to resolve it.");
                }

                // Prepare the direct claims to add or reactivate.
                List<ApplicationUserClaim> claimsToAdd = [];
                List<ApplicationUserClaim> claimsToUpdate = [];

                List<OrganisationUserClaim> permissionsToAdd = [];
                List<OrganisationUserClaim> permissionsToUpdate = [];

                if (isOrganisation)
                {
                    // Get existing user permissions for this Organisation membership.
                    List<OrganisationUserClaim> existingUserPermissions = await _organisationUserPermissionRepo.GetQueryable(x =>
                        x.OrganisationMembershipId == organisationMembershipId, tracking: true).ToListAsync();

                    // Get the Organisation permission catalogue.
                    List<Permission> permissions = await _unitOfWork.GetRepository<Permission>().GetQueryable(x => x.RoleTypeId == roleType.Id).ToListAsync();

                    // Organisation permissions do not store MenuId.
                    // Each permission is assigned only once per Organisation membership.
                    List<string> additionalClaims = requestClaims.Select(x => x.Claim).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

                    foreach (string claimValue in additionalClaims)
                    {
                        // Verify that the Organisation permission exists and is active.
                        Permission? permission = permissions.FirstOrDefault(x => string.Equals(x.ClaimValue, claimValue, StringComparison.OrdinalIgnoreCase));
                        if (permission is null)
                        {
                            return Result<bool>.NotFound($"The permission '{claimValue}' does not exist.");
                        }

                        if (!permission.Active)
                        {
                            return Result<bool>.ValidationError($"The permission '{claimValue}' is inactive.");
                        }

                        // Check whether the user already has this permission.
                        OrganisationUserClaim? existing = existingUserPermissions.FirstOrDefault(x => x.PermissionId == permission.Id);
                        if (existing is null)
                        {
                            // Add a new direct Organisation permission.
                            permissionsToAdd.Add(new OrganisationUserClaim
                            {
                                OrganisationMembershipId = organisationMembershipId,
                                PermissionId = permission.Id,
                                Active = true
                            });
                        }
                        else if (!existing.Active)
                        {
                            // Reactivate an existing inactive permission.
                            existing.Active = true;
                            permissionsToUpdate.Add(existing);
                        }
                    }
                }
                else
                {
                    // Get existing direct Platform user claims.
                    List<ApplicationUserClaim> existingUserClaims = await _userClaimRepo.GetQueryable(x => x.UserId == userId && x.ClaimType == SeedingConstants.Administration.ClaimType,
                        tracking: true).ToListAsync();

                    foreach (ClaimMenuResponse claim in requestClaims)
                    {
                        // Check whether the user already has this direct claim.
                        ApplicationUserClaim? existing = existingUserClaims.FirstOrDefault(x => x.MenuId == claim.MenuId
                            && string.Equals(x.ClaimValue, claim.Claim, StringComparison.OrdinalIgnoreCase));

                        if (existing is null)
                        {
                            // Add the claim directly to the user.
                            claimsToAdd.Add(new ApplicationUserClaim
                            {
                                UserId = userId,
                                MenuId = claim.MenuId,
                                ClaimType = SeedingConstants.Administration.ClaimType,
                                ClaimValue = claim.Claim,
                                Active = true
                            });
                        }
                        else if (!existing.Active)
                        {
                            existing.Active = true;
                            claimsToUpdate.Add(existing);
                        }
                    }
                }

                // Persist the blacklist changes first.
                // This method does not blacklist claims missing from the request.
                if (claimsToRemoveFromBlackList.Count > 0)
                {
                    await _userClaimBlacklistRepo.DeleteRangeAsync(claimsToRemoveFromBlackList);
                }

                if (permissionsToAdd.Count > 0)
                {
                    await _organisationUserPermissionRepo.AddRangeAsync(permissionsToAdd);
                }

                if (claimsToAdd.Count > 0)
                {
                    await _userClaimRepo.AddRangeAsync(claimsToAdd);
                }

                if ((permissionsToUpdate.Count > 0 || claimsToUpdate.Count > 0)
                    && claimsToRemoveFromBlackList.Count == 0 && permissionsToAdd.Count == 0 && claimsToAdd.Count == 0)
                {
                    await _unitOfWork.SaveChangesAsync();
                }

                await transaction.CommitAsync();

                bool changed = claimsToAdd.Count > 0 || claimsToUpdate.Count > 0
                    || permissionsToAdd.Count > 0 || permissionsToUpdate.Count > 0
                    || claimsToRemoveFromBlackList.Count > 0;

                return Result<bool>.Success(changed);
            });

            if (result.IsSuccess && result.Value)
            {
                await _cacheService.RemoveByTag(CacheTags.Roles);

                _logger.LogInformation("Added or updated user claims for user {UserId} in organisation {OrganisationId}.",
                    request.UserId, request.OrganisationId);
            }

            return result;
        }
        catch (Exception exception) when (IsRoleClaimWriteConflict(exception))
        {
            return Result<bool>.Conflict("User claims changed concurrently. Retry the request.");
        }
    }

    private async Task<Result<bool>> AddUserClaims(EditClaimsRequest request)
    {
        if (!Guid.TryParseExact(request.UserId, "D", out Guid userKey))
        {
            return Result<bool>.ValidationError("Provide a user ID in hyphenated GUID format.");
        }

        string userId = userKey.ToString();

        ApplicationUser? user = await _userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return Result<bool>.NotFound("The user does not exist.");
        }

        if (!user.Active)
        {
            return Result<bool>.ValidationError("The user is inactive.");
        }

        if (request.Menus is null)
        {
            return Result<bool>.ValidationError("Provide a menu list.");
        }

        if (request.OrganisationId is not null && string.IsNullOrWhiteSpace(request.OrganisationId))
        {
            return Result<bool>.ValidationError("Provide a valid organisation ID.");
        }

        bool isOrganisation = request.OrganisationId is not null;

        string roleTypeCode = isOrganisation
            ? SeedingConstants.RoleTypes.OrganisationCode
            : SeedingConstants.RoleTypes.PlatformCode;

        RoleType? roleType = await _unitOfWork.GetRepository<RoleType>().GetQueryable(x => x.Code == roleTypeCode).SingleOrDefaultAsync();
        if (roleType is null)
        {
            return Result<bool>.NotFound("The role type does not exist.");
        }

        if (!roleType.Active)
        {
            return Result<bool>.ValidationError("The role type is inactive.");
        }

        string? organisationId = null;
        string organisationMembershipId = string.Empty;
        string organisationRoleId = string.Empty;

        if (isOrganisation)
        {
            if (!Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationKey))
            {
                return Result<bool>.ValidationError("Provide an organisation ID in hyphenated GUID format.");
            }

            organisationId = organisationKey.ToString();

            // Get the Organisation and verify that it is active.
            Organisation? organisation = await _organisationRepo.GetQueryable(x => x.Id == organisationId).SingleOrDefaultAsync();
            if (organisation is null)
            {
                return Result<bool>.NotFound("The organisation does not exist.");
            }

            if (!organisation.Active)
            {
                return Result<bool>.ValidationError("The organisation is inactive.");
            }

            // Verify that the user belongs to the Organisation.
            OrganisationMembership? membership = await _membershipRepo.GetQueryable(x => x.UserId == userId && x.OrganisationId == organisationId).OrderByDescending(x => x.Active).ThenBy(x => x.Id).FirstOrDefaultAsync();
            if (membership is null)
            {
                return Result<bool>.NotFound("The user does not have a membership in the specified organisation.");
            }

            if (!membership.Active)
            {
                return Result<bool>.ValidationError("The organisation membership is inactive.");
            }

            // Get the role assigned to the Organisation membership.
            ApplicationRole? membershipRole = await _roleRepo.GetQueryable(x => x.Id == membership.RoleId).SingleOrDefaultAsync();
            if (membershipRole is null)
            {
                return Result<bool>.NotFound("The membership role does not exist.");
            }

            if (!membershipRole.Active)
            {
                return Result<bool>.ValidationError("The membership role is inactive.");
            }

            if (membershipRole.RoleTypeId != roleType.Id)
            {
                return Result<bool>.ValidationError("The membership role does not belong to the Organisation role type.");
            }

            organisationMembershipId = membership.Id;
            organisationRoleId = membership.RoleId;
        }

        // Validate the menu IDs and claim values before retrieving the menus.
        List<MenuClaimRequest> requestedMenus = request.Menus.ToList();
        List<string> menuIds = [];

        foreach (MenuClaimRequest requestedMenu in requestedMenus)
        {
            if (requestedMenu is null || !Guid.TryParseExact(requestedMenu.MenuId, "D", out Guid menuKey))
            {
                return Result<bool>.ValidationError("Provide a menu ID in hyphenated GUID format.");
            }

            if (requestedMenu.Claims is null)
            {
                return Result<bool>.ValidationError($"Provide a claim list for menu '{requestedMenu.MenuId}'.");
            }

            string menuId = menuKey.ToString();

            if (!menuIds.Contains(menuId))
            {
                menuIds.Add(menuId);
            }

            foreach (string value in requestedMenu.Claims)
            {
                if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > 128 || value.Any(char.IsControl))
                {
                    return Result<bool>.ValidationError("Provide a claim value of at most 128 characters with no control characters.");
                }
            }
        }

        // Get all active menus and inactive menus referenced in the request.
        List<Menu> menus = await _menuRepo.GetQueryable(x => x.Active || menuIds.Contains(x.Id)).Include(x => x.MenuClaims).OrderBy(x => x.OrderId).ToListAsync();

        // Get the claims submitted through the request.
        List<ClaimMenuResponse> requestClaims = [];

        foreach (MenuClaimRequest requestedMenu in requestedMenus)
        {
            string menuId = Guid.Parse(requestedMenu.MenuId).ToString();

            Menu? menu = menus.FirstOrDefault(x => x.Id == menuId);
            if (menu is null)
            {
                return Result<bool>.NotFound($"The menu '{menuId}' does not exist.");
            }

            if (!menu.Active)
            {
                return Result<bool>.ValidationError($"The menu '{menuId}' is inactive.");
            }

            foreach (string value in requestedMenu.Claims)
            {
                string claimValue = value.Trim();

                // Verify that the claim belongs to the menu and role type.
                MenuClaim? menuClaim = menu.MenuClaims.FirstOrDefault(x => x.RoleTypeId == roleType.Id && string.Equals(x.ClaimValue, claimValue, StringComparison.OrdinalIgnoreCase));
                if (menuClaim is null)
                {
                    return Result<bool>.ValidationError($"The claim '{claimValue}' is not associated with menu '{menuId}' for the specified role type.");
                }

                if (!menuClaim.Active)
                {
                    return Result<bool>.ValidationError($"The menu claim '{claimValue}' is inactive.");
                }

                bool alreadyAdded = requestClaims.Any(x => x.MenuId == menuId && string.Equals(x.Claim, claimValue, StringComparison.OrdinalIgnoreCase));
                if (!alreadyAdded)
                {
                    requestClaims.Add(new ClaimMenuResponse
                    {
                        MenuId = menuId,
                        Claim = claimValue
                    });
                }
            }
        }

        // Get the user's role claims and existing direct user claims.
        List<ClaimMenuResponse> roleClaims = [];
        List<ApplicationUserClaim> existingUserClaims = [];
        List<OrganisationUserClaim> existingUserPermissions = [];
        List<Permission> permissions = [];

        if (isOrganisation)
        {
            // Get the claims assigned to the Organisation role.
            List<string> organizationClaims = await _organisationRolePermissionRepo.GetQueryable(x => x.OrganisationId == organisationId && x.RoleId == organisationRoleId
                && x.Active && x.Permission.Active && x.Permission.RoleTypeId == roleType.Id).Select(x => x.Permission.ClaimValue).ToListAsync();

            // Get the user's existing direct permissions for this Organisation.
            // These will be deleted and replaced with the new direct permissions.
            existingUserPermissions = await _organisationUserPermissionRepo.GetQueryable(x => x.OrganisationMembershipId == organisationMembershipId, tracking: true).ToListAsync();

            // Get the Organisation permission catalogue.
            permissions = await _unitOfWork.GetRepository<Permission>().GetQueryable(x => x.RoleTypeId == roleType.Id).ToListAsync();

            // Verify that the requested claims exist as Organisation permissions.
            foreach (ClaimMenuResponse claim in requestClaims)
            {
                Permission? permission = permissions.FirstOrDefault(x =>
                    string.Equals(x.ClaimValue, claim.Claim, StringComparison.OrdinalIgnoreCase));

                if (permission is null)
                {
                    return Result<bool>.NotFound($"The permission '{claim.Claim}' does not exist.");
                }

                if (!permission.Active)
                {
                    return Result<bool>.ValidationError($"The permission '{claim.Claim}' is inactive.");
                }
            }

            // Match Organisation role claims to their menus through MenuClaim.
            // OrganisationRoleClaim does not store MenuId.
            foreach (Menu menu in menus.Where(x => x.Active))
            {
                foreach (MenuClaim menuClaim in menu.MenuClaims.Where(x => x.Active && x.RoleTypeId == roleType.Id))
                {
                    bool exists = organizationClaims.Any(x => string.Equals(x, menuClaim.ClaimValue, StringComparison.OrdinalIgnoreCase));

                    if (exists && !roleClaims.Any(x => x.MenuId == menu.Id && string.Equals(x.Claim, menuClaim.ClaimValue, StringComparison.OrdinalIgnoreCase)))
                    {
                        roleClaims.Add(new ClaimMenuResponse
                        {
                            MenuId = menu.Id,
                            Claim = menuClaim.ClaimValue
                        });
                    }
                }
            }
        }
        else
        {
            // Get the user's active Platform roles.
            List<string> roleIds = await _userRoleRepo.GetQueryable(x => x.UserId == userId && x.Active && x.Role.Active && x.Role.RoleType.Active
                && x.Role.RoleTypeId == roleType.Id).Select(x => x.RoleId).ToListAsync();

            // Get the claims assigned to those roles.
            // We are not removing or changing the role claims.
            List<ApplicationRoleClaim> assignedRoleClaims = await _roleClaimRepo.GetQueryable(x => roleIds.Contains(x.RoleId) && x.Active
                && x.ClaimType == SeedingConstants.Administration.ClaimType && x.ClaimValue != null).ToListAsync();

            // Get existing direct Platform user claims.
            // These will be deleted and replaced with the new direct claims.
            existingUserClaims = await _userClaimRepo.GetQueryable(x => x.UserId == userId && x.ClaimType == SeedingConstants.Administration.ClaimType, tracking: true).ToListAsync();

            // Match Platform role claims to their menus.
            // A role claim without MenuId can belong to any matching menu.
            foreach (Menu menu in menus.Where(x => x.Active))
            {
                foreach (MenuClaim menuClaim in menu.MenuClaims.Where(x => x.Active && x.RoleTypeId == roleType.Id))
                {
                    bool exists = assignedRoleClaims.Any(x => string.Equals(x.ClaimValue, menuClaim.ClaimValue, StringComparison.OrdinalIgnoreCase)
                        && (x.MenuId == null || x.MenuId == menu.Id));

                    if (exists && !roleClaims.Any(x => x.MenuId == menu.Id && string.Equals(x.Claim, menuClaim.ClaimValue, StringComparison.OrdinalIgnoreCase)))
                    {
                        roleClaims.Add(new ClaimMenuResponse
                        {
                            MenuId = menu.Id,
                            Claim = menuClaim.ClaimValue
                        });
                    }
                }
            }
        }

        // Claims in the request that are not in the role claims.
        // These are additional claims that must be assigned directly to the user.
        List<ClaimMenuResponse> claimsInRequestNotInRole = requestClaims.Where(r => !roleClaims.Any(rc => rc.MenuId == r.MenuId
                && string.Equals(rc.Claim, r.Claim, StringComparison.OrdinalIgnoreCase))).ToList();

        // Claims in the role claims but not in the request.
        // These claims must be added to the user's blacklist.
        List<ClaimMenuResponse> claimsInRoleNotInRequest = roleClaims.Where(rc => !requestClaims.Any(r => r.MenuId == rc.MenuId
                && string.Equals(r.Claim, rc.Claim, StringComparison.OrdinalIgnoreCase))).ToList();

        // Claims in the request that are also in the role claims.
        // If any of these claims are blacklisted, they must be removed from the blacklist.
        List<ClaimMenuResponse> claimsInRequestAndRole = requestClaims.Where(r => roleClaims.Any(rc => rc.MenuId == r.MenuId
                && string.Equals(rc.Claim, r.Claim, StringComparison.OrdinalIgnoreCase))).ToList();

        // Get existing blacklisted claims for the user.
        // Platform users have OrganisationId = null.
        // Organisation users have their selected OrganisationId.
        List<UserClaimBlacklist> roleBlackList = await _userClaimBlacklistRepo.GetQueryable(x => x.UserId == userId && x.OrganisationId == organisationId, tracking: true).ToListAsync();

        // Find claims that must be removed from the blacklist.
        List<UserClaimBlacklist> claimsToRemoveFromBlackList = roleBlackList.Where(blacklisted => blacklisted.Active && (claimsInRequestAndRole.Any(rc => rc.MenuId == blacklisted.MenuId
            && string.Equals(rc.Claim, blacklisted.Claim, StringComparison.OrdinalIgnoreCase))
            || !claimsInRoleNotInRequest.Any(rc => rc.MenuId == blacklisted.MenuId
            && string.Equals(rc.Claim, blacklisted.Claim, StringComparison.OrdinalIgnoreCase)))).ToList();

        // Prepare the role claims that must be added to the blacklist.
        List<UserClaimBlacklist> roleBlacklistToAdd = [];
        bool blacklistReactivated = false;

        foreach (ClaimMenuResponse claim in claimsInRoleNotInRequest)
        {
            // Check whether the user already has this claim in the blacklist.
            UserClaimBlacklist? existing = roleBlackList.FirstOrDefault(x => x.MenuId == claim.MenuId && string.Equals(x.Claim, claim.Claim, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                // Add a new blacklist record for a role claim missing from the request.
                roleBlacklistToAdd.Add(new UserClaimBlacklist
                {
                    UserId = userId,
                    OrganisationId = organisationId,
                    MenuId = claim.MenuId,
                    Claim = claim.Claim,
                    Active = true
                });
            }
            else if (!existing.Active)
            {
                existing.Active = true;
                blacklistReactivated = true;
            }
        }

        // Prepare the new direct user claims.
        // The old direct user claims will be deleted before adding these.
        List<ApplicationUserClaim> claimsToAdd = [];
        List<OrganisationUserClaim> permissionsToAdd = [];

        if (isOrganisation)
        {
            // Get additional Organisation claims that are not provided by the role.
            // Only one direct permission is needed per claim value.
            List<string> additionalClaims = claimsInRequestNotInRole.Select(x => x.Claim)
                .Where(x => !roleClaims.Any(rc => string.Equals(rc.Claim, x, StringComparison.OrdinalIgnoreCase)))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            foreach (string claimValue in additionalClaims)
            {
                // Find the corresponding Organisation permission.
                Permission? permission = permissions.FirstOrDefault(x => x.Active && string.Equals(x.ClaimValue, claimValue, StringComparison.OrdinalIgnoreCase));
                if (permission is null)
                {
                    return Result<bool>.NotFound($"The permission '{claimValue}' does not exist.");
                }

                // Prepare the new direct permission for the user's membership.
                permissionsToAdd.Add(new OrganisationUserClaim
                {
                    OrganisationMembershipId = organisationMembershipId,
                    PermissionId = permission.Id,
                    Active = true
                });
            }
        }
        else
        {
            // Create direct Platform user claims from claimsInRequestNotInRole.
            claimsToAdd = claimsInRequestNotInRole.Select(rc => new ApplicationUserClaim
            {
                UserId = userId,
                ClaimType = SeedingConstants.Administration.ClaimType,
                ClaimValue = rc.Claim,
                Active = true,
                MenuId = rc.MenuId
            }).ToList();
        }

        // Delete all existing direct user claims.
        // Role claims are not deleted because they belong to the role, not the user.
        if (isOrganisation)
        {
            // Delete direct permissions only for the selected Organisation membership.
            if (existingUserPermissions.Count > 0)
            {
                await _organisationUserPermissionRepo.DeleteRangeAsync(existingUserPermissions);
            }
        }
        else if (existingUserClaims.Count > 0)
        {
            // Delete the user's existing direct Platform claims.
            await _userClaimRepo.DeleteRangeAsync(existingUserClaims);
        }

        // Remove claims from the user's blacklist when they are now included
        // in the request or no longer need to be blacklisted.
        if (claimsToRemoveFromBlackList.Count > 0)
        {
            await _userClaimBlacklistRepo.DeleteRangeAsync(claimsToRemoveFromBlackList);
        }

        // Insert the new blacklist records for role claims missing from the request.
        if (roleBlacklistToAdd.Count > 0)
        {
            await _userClaimBlacklistRepo.AddRangeAsync(roleBlacklistToAdd);
        }

        // Insert the replacement direct user claims.
        if (isOrganisation)
        {
            // Insert additional permissions for the Organisation membership.
            if (permissionsToAdd.Count > 0)
            {
                await _organisationUserPermissionRepo.AddRangeAsync(permissionsToAdd);
            }
        }
        else if (claimsToAdd.Count > 0)
        {
            // Insert additional direct Platform user claims.
            await _userClaimRepo.AddRangeAsync(claimsToAdd);
        }

        if (blacklistReactivated && existingUserPermissions.Count == 0 && existingUserClaims.Count == 0
            && claimsToRemoveFromBlackList.Count == 0 && roleBlacklistToAdd.Count == 0 && permissionsToAdd.Count == 0 && claimsToAdd.Count == 0)
        {
            await _unitOfWork.SaveChangesAsync();
        }

        return Result<bool>.Success(true);
    }

    private static bool IsRoleClaimWriteConflict(Exception exception) => exception switch
    {
        SqlException { Number: 1205 or 2601 or 2627 } => true,
        DbUpdateConcurrencyException => true,
        AggregateException aggregate => aggregate.InnerExceptions.Any(IsRoleClaimWriteConflict),
        { InnerException: Exception inner } => IsRoleClaimWriteConflict(inner),
        _ => false
    };

    private async Task<Result<bool>> StageRoleClaims(UpdateRoleClaimsRequest request)
    {
        if (!Guid.TryParseExact(request.RoleId, "D", out Guid roleKey))
        {
            return Result<bool>.ValidationError("Provide a role ID in hyphenated GUID format.");
        }

        string roleId = roleKey.ToString();
        ApplicationRole? role = await _roleRepo
            .GetQueryable(x => x.Id == roleId)
            .SingleOrDefaultAsync();

        if (role is null)
        {
            return Result<bool>.NotFound("The role does not exist.");
        }

        if (!role.Active)
        {
            return Result<bool>.ValidationError("The role is inactive.");
        }

        RoleType? roleType = await _unitOfWork
            .GetRepository<RoleType>()
            .GetQueryable(x => x.Id == role.RoleTypeId)
            .SingleOrDefaultAsync();

        if (roleType is null)
        {
            return Result<bool>.NotFound("The role type does not exist.");
        }

        if (!roleType.Active)
        {
            return Result<bool>.ValidationError("The role type is inactive.");
        }

        if (role.RoleTypeId != request.RoleTypeId)
        {
            return Result<bool>.ValidationError("The specified role type does not match the role's assigned role type.");
        }

        string? organisationId = null;
        if (roleType.Code == SeedingConstants.RoleTypes.OrganisationCode)
        {
            if (string.IsNullOrWhiteSpace(request.OrganisationId))
            {
                return Result<bool>.ValidationError("An organisation ID is required for Organisation roles.");
            }

            if (!Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationKey))
            {
                return Result<bool>.ValidationError("Provide an organisation ID in hyphenated GUID format.");
            }

            organisationId = organisationKey.ToString();
            Organisation? organisation = await _organisationRepo.GetQueryable(x => x.Id == organisationId).SingleOrDefaultAsync();
            if (organisation is null)
            {
                return Result<bool>.NotFound("The organisation does not exist.");
            }

            if (!organisation.Active)
            {
                return Result<bool>.ValidationError("The organisation is inactive.");
            }
        }
        else if (roleType.Code == SeedingConstants.RoleTypes.PlatformCode)
        {
            if (request.OrganisationId is not null)
            {
                return Result<bool>.ValidationError("An organisation ID cannot be supplied for Platform roles.");
            }
        }
        else
        {
            return Result<bool>.ValidationError("The role type does not support claim assignments.");
        }

        if (request.Menus is null)
        {
            return Result<bool>.ValidationError("Provide a menu list.");
        }

        List<MenuClaimsRequest> requestedMenus = [];
        foreach (MenuClaimsRequest menu in request.Menus)
        {
            if (menu is null || !Guid.TryParseExact(menu.MenuId, "D", out Guid menuKey))
            {
                return Result<bool>.ValidationError("Provide a menu ID in hyphenated GUID format.");
            }

            if (menu.Claims is null)
            {
                return Result<bool>.ValidationError("Provide a claim list for each menu.");
            }

            string menuId = menuKey.ToString();
            MenuClaimsRequest? requestedMenu = requestedMenus.FirstOrDefault(x => x.MenuId == menuId);
            if (requestedMenu is null)
            {
                requestedMenu = new MenuClaimsRequest { MenuId = menuId };
                requestedMenus.Add(requestedMenu);
            }

            foreach (string value in menu.Claims)
            {
                if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > 128 || value.Any(char.IsControl))
                {
                    return Result<bool>.ValidationError("Provide a claim value of at most 128 characters with no control characters.");
                }

                string claimValue = value.Trim();
                if (!requestedMenu.Claims.Contains(claimValue, StringComparer.OrdinalIgnoreCase))
                {
                    requestedMenu.Claims.Add(claimValue);
                }
            }
        }

        string[] menuIds = requestedMenus.Select(x => x.MenuId).ToArray();
        if (menuIds.Length == 0)
        {
            return Result<bool>.Success(false);
        }

        string[] requestedValues = requestedMenus.SelectMany(x => x.Claims).Select(x => x.ToUpperInvariant()).Distinct().ToArray();
        List<Menu> menus = await _menuRepo.GetQueryable(x => menuIds.Contains(x.Id))
            .Include(x => x.MenuClaims.Where(claim => requestedValues.Contains(claim.ClaimValue.ToUpper()))).ToListAsync();
        List<MenuClaim> selectedClaims = [];
        foreach (MenuClaimsRequest requestedMenu in requestedMenus)
        {
            string menuId = requestedMenu.MenuId;
            Menu? menu = menus.FirstOrDefault(x => x.Id == menuId);
            if (menu is null)
            {
                return Result<bool>.NotFound($"The menu '{menuId}' does not exist.");
            }

            if (!menu.Active)
            {
                return Result<bool>.ValidationError($"The menu '{menuId}' is inactive.");
            }

            foreach (string claimValue in requestedMenu.Claims)
            {
                IEnumerable<MenuClaim> matchingClaims = menu.MenuClaims.Where(x => string.Equals(x.ClaimValue, claimValue, StringComparison.OrdinalIgnoreCase));
                if (!matchingClaims.Any())
                {
                    return Result<bool>.ValidationError($"The claim '{claimValue}' is not associated with menu '{menuId}'.");
                }

                MenuClaim? matchingClaim = matchingClaims.FirstOrDefault(x => x.RoleTypeId == role.RoleTypeId && x.Active)
                    ?? matchingClaims.FirstOrDefault(x => x.RoleTypeId == role.RoleTypeId);
                if (matchingClaim is null)
                {
                    return Result<bool>.ValidationError($"The menu claim '{claimValue}' does not belong to the specified role type.");
                }

                if (!matchingClaim.Active)
                {
                    return Result<bool>.ValidationError($"The menu claim '{claimValue}' is inactive.");
                }

                selectedClaims.Add(matchingClaim);
            }
        }

        if (selectedClaims.Count == 0)
        {
            return Result<bool>.Success(false);
        }

        if (organisationId is not null)
        {
            return await StageOrganisationRoleClaims(role, organisationId, selectedClaims);
        }

        return await StagePlatformRoleClaims(role, selectedClaims);
    }

    private async Task<Result<bool>> StagePlatformRoleClaims(ApplicationRole role, List<MenuClaim> selectedClaims)
    {
        if (role.Code != SeedingConstants.Roles.SuperAdminCode && selectedClaims.Any(x =>
            SeedingConstants.Administration.PermissionCodes.Contains(x.ClaimValue, StringComparer.OrdinalIgnoreCase)))
        {
            return Result<bool>.ValidationError("Administration claims are reserved for the Super Admin role.");
        }

        string claimType = SeedingConstants.Administration.ClaimType;
        string[] menuIds = selectedClaims.Select(x => x.MenuId).Distinct().ToArray();
        string[] values = selectedClaims.Select(x => x.ClaimValue.ToUpperInvariant()).Distinct().ToArray();

        List<ApplicationRoleClaim> existing = await _roleClaimRepo.GetQueryable(x => x.RoleId == role.Id && x.ClaimType == claimType
            && (x.MenuId == null || menuIds.Contains(x.MenuId)) && x.ClaimValue != null && values.Contains(x.ClaimValue.ToUpper()), tracking: true).ToListAsync();

        List<ApplicationRoleClaim> additions = [];

        bool reactivated = false;
        foreach (MenuClaim claim in selectedClaims)
        {
            IEnumerable<ApplicationRoleClaim> matches = existing.Where(x => string.Equals(x.ClaimValue, claim.ClaimValue, StringComparison.OrdinalIgnoreCase));
            if (matches.Any(x => x.Active && (x.MenuId == null || x.MenuId == claim.MenuId)))
            {
                continue;
            }

            ApplicationRoleClaim? inactive = matches.FirstOrDefault(x => x.MenuId == claim.MenuId);
            if (inactive is not null)
            {
                inactive.Active = true;
                reactivated = true;
                continue;
            }

            ApplicationRoleClaim addition = new()
            {
                RoleId = role.Id, MenuId = claim.MenuId, ClaimType = claimType, ClaimValue = claim.ClaimValue, Active = true
            };
            additions.Add(addition);
            existing.Add(addition);
        }

        if (additions.Count > 0)
        {
            _roleClaimRepo.AddRange(additions);
        }

        return Result<bool>.Success(reactivated || additions.Count > 0);
    }

    private async Task<Result<bool>> StageOrganisationRoleClaims(ApplicationRole role, string organisationId, List<MenuClaim> selectedClaims)
    {
        string[] values = selectedClaims.Select(x => x.ClaimValue.ToUpperInvariant()).Distinct().ToArray();
        List<Permission> permissions = await _unitOfWork.GetRepository<Permission>().GetQueryable(x => values.Contains(x.ClaimValue.ToUpper())).ToListAsync();
        List<string> permissionIds = [];
        foreach (string claimValue in selectedClaims.Select(x => x.ClaimValue).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            IEnumerable<Permission> matches = permissions.Where(x => string.Equals(x.ClaimValue, claimValue, StringComparison.OrdinalIgnoreCase));
            if (!matches.Any())
            {
                return Result<bool>.NotFound($"The permission '{claimValue}' does not exist.");
            }

            Permission? permission = matches.FirstOrDefault(x => x.RoleTypeId == role.RoleTypeId && x.Active)
                ?? matches.FirstOrDefault(x => x.RoleTypeId == role.RoleTypeId);
            if (permission is null)
            {
                return Result<bool>.ValidationError($"The permission '{claimValue}' does not belong to the specified role type.");
            }

            if (!permission.Active)
            {
                return Result<bool>.ValidationError($"The permission '{claimValue}' is inactive.");
            }

            permissionIds.Add(permission.Id);
        }

        List<OrganisationRoleClaim> existing = await _organisationRolePermissionRepo.GetQueryable(x => x.OrganisationId == organisationId
            && x.RoleId == role.Id && permissionIds.Contains(x.PermissionId), tracking: true).ToListAsync();
        List<OrganisationRoleClaim> additions = [];
        bool reactivated = false;
        foreach (string permissionId in permissionIds)
        {
            OrganisationRoleClaim? grant = existing.FirstOrDefault(x => x.PermissionId == permissionId);
            if (grant is null)
            {
                grant = new OrganisationRoleClaim { OrganisationId = organisationId, RoleId = role.Id, PermissionId = permissionId };
                additions.Add(grant);
                existing.Add(grant);
            }
            else if (!grant.Active)
            {
                grant.Active = true;
                reactivated = true;
            }
        }

        if (additions.Count > 0)
        {
            _organisationRolePermissionRepo.AddRange(additions);
        }

        return Result<bool>.Success(reactivated || additions.Count > 0);
    }


    private async Task<Result<AddUsersToRoleResponse>> AddOrganisationRoles(AddUsersToRoleRequest request, ApplicationRole role)
    {
        if (string.IsNullOrWhiteSpace(request.OrganisationId))
        {
            return Result<AddUsersToRoleResponse>.ValidationError("An organisation ID is required for organisation roles.");
        }

        string organisationId = request.OrganisationId.ToLowerInvariant();
        if (!await _organisationRepo.AnyAsync(x => x.Id == organisationId))
        {
            return Result<AddUsersToRoleResponse>.NotFound("The organisation does not exist.");
        }

        string[] userIds = request.UserIds.Select(x => x.ToLowerInvariant()).Distinct().ToArray();
        List<string> foundUserIds = await _userManager.Users.Where(x => userIds.Contains(x.Id)).Select(x => x.Id).ToListAsync();
        Dictionary<string, string> storedUserIds = foundUserIds.ToDictionary(x => x, StringComparer.OrdinalIgnoreCase);
        return await AssignMemberships();

        async Task<Result<AddUsersToRoleResponse>> AssignMemberships()
        {
            List<OrganisationMembership> memberships = await _membershipRepo.GetByAsync(x => x.OrganisationId == organisationId && userIds.Contains(x.UserId),
                orderBy: query => query.OrderByDescending(x => x.Active).ThenByDescending(x => x.UpdatedAt).ThenBy(x => x.Id),
                include: query => query.Include(x => x.Role), tracking: true);
            Dictionary<string, OrganisationMembership> membershipsByUser = memberships.GroupBy(x => x.UserId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(x => x.Key, x => x.First(), StringComparer.OrdinalIgnoreCase);

            HashSet<string> processedUserIds = new(StringComparer.OrdinalIgnoreCase);
            List<OrganisationMembership> membershipsToAdd = [];
            List<OrganisationMembership> membershipsToUpdate = [];
            List<string> addedUserIds = [];
            List<string> alreadyAssignedUserIds = [];
            List<SkippedUserResponse> skipped = [];
            foreach (string userId in request.UserIds)
            {
                bool duplicateUserId = !processedUserIds.Add(userId);
                if (duplicateUserId || !storedUserIds.TryGetValue(userId, out string? storedUserId))
                {
                    skipped.Add(new SkippedUserResponse { UserId = userId, Reason = duplicateUserId ? "The user ID is repeated in the request." : "The user does not exist." });
                    continue;
                }

                if (!membershipsByUser.TryGetValue(storedUserId, out OrganisationMembership? membership))
                {
                    membershipsToAdd.Add(new OrganisationMembership { OrganisationId = organisationId, UserId = storedUserId, RoleId = role.Id });
                }
                else if (membership.Active && membership.RoleId == role.Id)
                {
                    alreadyAssignedUserIds.Add(storedUserId);
                    continue;
                }
                else
                {
                    membershipsToUpdate.Add(membership);
                }

                addedUserIds.Add(storedUserId);
            }

            if (addedUserIds.Count > 0 && (!role.Active || !role.RoleType.Active))
            {
                return Result<AddUsersToRoleResponse>.Conflict("The role and its role type must both be active.");
            }

            int ownerCount = role.Code == SeedingConstants.Roles.OwnerCode ? 0
                : membershipsToUpdate.Count(x => x.Active && x.Role.Code == SeedingConstants.Roles.OwnerCode);
            bool requiresTransaction = ownerCount > 0 || (membershipsToUpdate.Count > 0 && membershipsToAdd.Count > 0);
            if (requiresTransaction && !_unitOfWork.HasActiveTransaction)
            {
                return await AssignWithinTransaction(AssignMemberships);
            }


            if (!await CanReplaceOwners(organisationId, ownerCount))
            {
                return Result<AddUsersToRoleResponse>.Conflict("Owner replacement requires a serializable transaction and at least one remaining active Owner.");
            }

            if (membershipsToUpdate.Count > 0)
            {
                foreach (OrganisationMembership membership in membershipsToUpdate)
                {
                    membership.RoleId = role.Id;
                    membership.Active = true;
                }

                await _membershipRepo.UpdateRangeAsync(membershipsToUpdate);
            }

            if (membershipsToAdd.Count > 0)
            {
                await _membershipRepo.AddRangeAsync(membershipsToAdd);
            }

            return Result<AddUsersToRoleResponse>.Success(new AddUsersToRoleResponse { AddedUserIds = addedUserIds, AlreadyAssignedUserIds = alreadyAssignedUserIds, Skipped = skipped });
        }
    }

    private async Task<Result<RemoveUsersFromRoleResponse>> ReplaceOrganisationRoles(RemoveUsersFromRoleRequest request, ApplicationRole oldRole,
        ApplicationRole newRole, Dictionary<string, string> storedUserIds)
    {
        if (string.IsNullOrWhiteSpace(request.OrganisationId))
        {
            return Result<RemoveUsersFromRoleResponse>.ValidationError("An organisation ID is required for organisation roles.");
        }

        string organisationId = request.OrganisationId.ToLowerInvariant();
        if (!await _organisationRepo.AnyAsync(x => x.Id == organisationId))
        {
            return Result<RemoveUsersFromRoleResponse>.NotFound("The organisation does not exist.");
        }

        string[] userIds = storedUserIds.Values.ToArray();
        Dictionary<string, OrganisationMembership> memberships = await _membershipRepo.GetQueryable(
            x => x.OrganisationId == organisationId && x.Active && x.RoleId == oldRole.Id && userIds.Contains(x.UserId), tracking: true)
            .ToDictionaryAsync(x => x.UserId, StringComparer.OrdinalIgnoreCase);
        HashSet<string> processedUserIds = new(StringComparer.OrdinalIgnoreCase);
        List<OrganisationMembership> membershipsToUpdate = [];
        List<SkippedUserResponse> skipped = [];

        foreach (string userId in request.UserIds)
        {
            string reason;
            if (!processedUserIds.Add(userId))
            {
                reason = "The user ID is repeated in the request.";
            }
            else if (!storedUserIds.ContainsKey(userId))
            {
                reason = "The user does not exist.";
            }
            else if (!memberships.TryGetValue(userId, out OrganisationMembership? membership))
            {
                reason = "The user does not have the previous role in this organisation.";
            }
            else
            {
                membershipsToUpdate.Add(membership);
                continue;
            }

            skipped.Add(new SkippedUserResponse { UserId = userId, Reason = reason });
        }

        if (membershipsToUpdate.Count == 0)
        {
            return Result<RemoveUsersFromRoleResponse>.Success(new RemoveUsersFromRoleResponse { Skipped = skipped });
        }

        if (!newRole.Active || !newRole.RoleType.Active)
        {
            return Result<RemoveUsersFromRoleResponse>.Conflict("The replacement role and its role type must both be active.");
        }

        if (oldRole.Code == SeedingConstants.Roles.OwnerCode && !await CanReplaceOwners(organisationId, membershipsToUpdate.Count))
        {
            return Result<RemoveUsersFromRoleResponse>.Conflict("The organisation must retain an active Owner.");
        }

        foreach (OrganisationMembership membership in membershipsToUpdate)
        {
            membership.RoleId = newRole.Id;
        }

        await _membershipRepo.UpdateRangeAsync(membershipsToUpdate);
        List<string> updatedUserIds = membershipsToUpdate.Select(x => x.UserId).ToList();
        return Result<RemoveUsersFromRoleResponse>.Success(new RemoveUsersFromRoleResponse { UpdatedUserIds = updatedUserIds, Skipped = skipped });
    }

    private async Task<Result<T>> WithRoleWriteLock<T>(string roleId, Func<Task<Result<T>>> write)
    {
        if (!_unitOfWork.UsesSqlServer)
        {
            return await write();
        }

        CancellationToken cancellationToken = _httpContextAccessor.HttpContext?.RequestAborted ?? CancellationToken.None;
        if (_unitOfWork.HasActiveTransaction)
        {
            await _unitOfWork.AcquireRoleWriteLockAsync(roleId, cancellationToken);
            return await write();
        }

        return await _unitOfWork.ExecuteWithStrategyAsync(async () =>
        {
            await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable, cancellationToken);
            await _unitOfWork.AcquireRoleWriteLockAsync(roleId, cancellationToken);
            Result<T> result = await write();
            if (result.IsSuccess)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return result;
        });
    }

    private async Task<Result<T>> AssignWithinTransaction<T>(Func<Task<Result<T>>> assign)
    {
        try
        {
            return await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
                Result<T> result = await assign();
                if (result.IsSuccess)
                {
                    await transaction.CommitAsync();
                }

                return result;
            });
        }
        catch (Exception exception) when (exception is SqlException { Number: 1205 }
            || exception.InnerException is SqlException { Number: 1205 }
            || exception is AggregateException aggregate && aggregate.Flatten().InnerExceptions.Any(x => x.InnerException is SqlException { Number: 1205 }))
        {
            return Result<T>.Conflict("A concurrent write prevented the organisation role assignment.");
        }
    }


    private async Task<bool> CanReplaceOwners(string organisationId, int ownerCount)
    {
        return ownerCount == 0 || (_unitOfWork.HasSerializableTransaction && await _membershipRepo.CountAsync(
            x => x.OrganisationId == organisationId && x.Active && x.Role.Code == SeedingConstants.Roles.OwnerCode) > ownerCount);
    }


    private IQueryable<string> GetRoleIdsWithActiveAssignments(string[] roleIds)
    {
        IQueryable<string> userRoles = _userRoleRepo.GetQueryable(x => roleIds.Contains(x.RoleId) && x.Active && x.User.Active).Select(x => x.RoleId);
        IQueryable<string> memberships = _unitOfWork.GetRepository<OrganisationMembership>().GetQueryable(x => roleIds.Contains(x.RoleId) && x.Active).Select(x => x.RoleId);
        return userRoles.Union(memberships);
    }


    private IQueryable<string> GetDependentRoleIds(string[] roleIds)
    {
        IQueryable<string> userRoles = _userRoleRepo.GetQueryable(x => roleIds.Contains(x.RoleId)).Select(x => x.RoleId);
        IQueryable<string> memberships = _unitOfWork.GetRepository<OrganisationMembership>().GetQueryable(x => roleIds.Contains(x.RoleId)).Select(x => x.RoleId);
        IQueryable<string> claims = _unitOfWork.GetRepository<ApplicationRoleClaim>().GetQueryable(x => roleIds.Contains(x.RoleId)).Select(x => x.RoleId);

        IQueryable<string> organisationPermissions = _organisationRolePermissionRepo.GetQueryable(x => roleIds.Contains(x.RoleId)).Select(x => x.RoleId);

        return userRoles.Union(memberships).Union(claims).Union(organisationPermissions);
    }

    private void ApplyRoleUpdate(ApplicationRole role, UpdateRoleRequest request, NormalizedRole details, RoleType roleType)
    {
        _mapper.Map(request, role);
        role.Name = details.Name;
        role.NormalizedName = details.NormalizedName;
        role.Code = details.Code;
        role.Description = request.Description?.Trim() ?? string.Empty;
        role.RoleType = roleType;
        role.RoleTypeId = roleType.Id;
    }

    private NormalizedRole NormalizeRole(IRoleDetailsRequest request)
    {
        string name = request.Name.Trim();
        string code = request.Code.Trim().ToUpperInvariant();

        return new NormalizedRole(name, code, _roleManager.NormalizeKey(name));
    }

    private readonly record struct NormalizedRole(string Name, string Code, string? NormalizedName);

    private static string? GetRoleTypeError(long roleTypeId, RoleType? roleType)
    {
        if (roleType is null)
        {
            return $"Role type ID '{roleTypeId}' does not exist.";
        }

        return roleType.Active ? null : $"Role type '{roleType.Name} ({roleType.Code})' is inactive.";
    }


    private static bool IsReservedRole(string name, string code) =>
        Seed.Foundation.Roles.Any(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase)
            || string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase))
        || string.Equals(code, SeedingConstants.Roles.CustomerCode, StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, SeedingConstants.Roles.CustomerName, StringComparison.OrdinalIgnoreCase);
}