using AutoMapper;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.OpenApi;
using Nexora.Caching.Interfaces;
using Nexora.Data.Interfaces;
using Nexora.Data.Pagination;
using Nexora.Models.Configurations;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Exceptions;
using Nexora.Models.Interfaces;
using Nexora.Models.Pagination;
using Nexora.Models.Results;
using Shared.Application.Caching.Tags;
using Shared.Application.Extensions;
using Shared.Application.Interfaces;
using StackExchange.Redis;
using Swashbuckle.AspNetCore.Swagger;
using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text.Json;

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
        _membershipRepo = _unitOfWork.GetRepository<OrganisationMembership>();
        _logger = serviceFactory.GetService<ILogger<RoleClaimService>>();
        _cacheService = serviceFactory.GetService<ICacheService>();
        _serviceFactory = serviceFactory;
        _roleCursorProtector = serviceFactory.GetService<IDataProtectionProvider>().CreateProtector("RoleClaimService.RoleCursor.v1");
    }

    public async Task ValidateRoleById(string roleId)
    {
        if (string.IsNullOrWhiteSpace(roleId))
            throw new InvalidDataException("Role ID cannot be empty.");

        ApplicationRole? role = await _roleManager.FindByIdAsync(roleId);
        if (role == null)
            throw new NotFoundException($"Role with ID {roleId} does not exist.");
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
        if (!await PermissionAccess.IsOrganisationAccessValid(request.OrganisationId, _httpContextAccessor, _unitOfWork))
            return Result<bool>.Forbidden(PermissionAccess.PermissionErrorMessage());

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

            if (role.RoleType.Code == AppConstants.RoleTypes.OrganisationCode)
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
                        tracking: true);

                    ApplicationUserRole? userRole = membership is null ? null : await _userRoleRepo.GetSingleByAsync(
                        x => x.UserId == user.Id && x.OrganisationMembershipId == membership.Id,
                        include: query => query.Include(x => x.Role), tracking: true);

                    if (membership is { Active: true } && userRole is { Active: true } && userRole.RoleId == role.Id)
                    {
                        return Result<bool>.Success(true);
                    }

                    if (!role.Active || !role.RoleType.Active)
                    {
                        return Result<bool>.Conflict("The role and its role type must both be active.");
                    }

                    bool replacingOwner = membership is { Active: true } && userRole is { Active: true }
                        && userRole.Role.Code == AppConstants.Roles.OwnerCode && role.Code != AppConstants.Roles.OwnerCode;

                    if ((replacingOwner || membership is null || !membership.Active || userRole is null) && !_unitOfWork.HasActiveTransaction)
                    {
                        return await AssignWithinTransaction(AssignMembership);
                    }

                    if (replacingOwner && !await CanReplaceOwners(organisationId, 1))
                    {
                        return Result<bool>.Conflict("Owner replacement requires a serializable transaction and at least one remaining active Owner.");
                    }

                    if (membership is null)
                    {
                        membership = new OrganisationMembership
                        {
                            OrganisationId = organisationId,
                            UserId = user.Id
                        };

                        await _membershipRepo.AddAsync(membership);
                    }
                    else
                    {
                        membership.Active = true;
                        await _membershipRepo.UpdateAsync(membership);
                    }

                    if (userRole is null)
                    {
                        await _userRoleRepo.AddAsync(new ApplicationUserRole
                        {
                            UserId = user.Id,
                            RoleId = role.Id,
                            OrganisationMembershipId = membership.Id,
                            Active = true
                        });
                    }
                    else
                    {
                        userRole.RoleId = role.Id;
                        userRole.Active = true;
                        await _userRoleRepo.UpdateAsync(userRole);
                    }

                    _logger.LogInformation("Saved organisation role {RoleId} for user {UserId} in organisation {OrganisationId}.", role.Id, user.Id, organisationId);
                    return Result<bool>.Success(true);
                }
            }

            if (role.RoleType.Code != AppConstants.RoleTypes.PlatformCode || request.OrganisationId is not null)
            {
                return Result<bool>.ValidationError("Platform assignments require a platform role without an organisation ID.");
            }

            if (string.IsNullOrWhiteSpace(role.Name))
            {
                return Result<bool>.Conflict("The role has no name for Identity assignment.");
            }

            ApplicationUserRole? platformRole = await _userRoleRepo.GetSingleByAsync(
                x => x.UserId == user.Id && x.OrganisationMembershipId == null, tracking: true);

            if (platformRole is { Active: true } && platformRole.RoleId == role.Id)
            {
                return Result<bool>.Success(true);
            }

            if (!role.Active || !role.RoleType.Active)
            {
                return Result<bool>.Conflict("The role and its role type must both be active.");
            }

            if (platformRole is not null && platformRole.RoleId != role.Id)
            {
                return Result<bool>.Conflict("The user already has an assigned platform role.");
            }

            try
            {
                if (platformRole is null)
                {
                    await _userRoleRepo.AddAsync(new ApplicationUserRole
                    {
                        UserId = user.Id,
                        RoleId = role.Id,
                        Active = true
                    });
                }
                else
                {
                    platformRole.Active = true;
                    await _userRoleRepo.UpdateAsync(platformRole);
                }
            }
            catch (DbUpdateException)
            {
                return Result<bool>.Conflict("The role assignment could not be saved.");
            }

            _logger.LogInformation("Saved assignment of role {RoleId} to user {UserId}.", role.Id, user.Id);
            return Result<bool>.Success(true);
        });
    }

    public async Task<Result<AddUsersToRoleResponse>> AddUsersToRole(AddUsersToRoleRequest request)
    {
        if (!await PermissionAccess.IsOrganisationAccessValid(request.OrganisationId, _httpContextAccessor, _unitOfWork))
            return Result<AddUsersToRoleResponse>.Forbidden(PermissionAccess.PermissionErrorMessage());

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

            if (role.RoleType.Code == AppConstants.RoleTypes.OrganisationCode)
            {
                return await AddOrganisationRoles(request, role);
            }

            if (role.RoleType.Code != AppConstants.RoleTypes.PlatformCode || request.OrganisationId is not null)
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

            List<ApplicationUserRole> existingAssignments = await _userRoleRepo.GetQueryable(
                x => userIds.Contains(x.UserId) && x.OrganisationMembershipId == null, tracking: true).ToListAsync();

            HashSet<string> processedUserIds = new(StringComparer.OrdinalIgnoreCase);
            List<ApplicationUserRole> newAssignments = [];
            List<ApplicationUserRole> assignmentsToUpdate = [];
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

                ApplicationUserRole? existingAssignment = existingAssignments.Where(x => x.UserId == storedUserId).SingleOrDefault();

                if (existingAssignment is not null)
                {
                    if (existingAssignment.RoleId != role.Id)
                    {
                        skipped.Add(new SkippedUserResponse { UserId = storedUserId, Reason = "The user already has an assigned platform role." });
                        continue;
                    }

                    if (existingAssignment.Active)
                    {
                        alreadyAssignedUserIds.Add(storedUserId);
                        continue;
                    }

                    assignmentsToUpdate.Add(existingAssignment);
                    continue;
                }

                newAssignments.Add(new ApplicationUserRole { UserId = storedUserId, RoleId = role.Id, Active = true });
            }

            if (newAssignments.Count > 0 || assignmentsToUpdate.Count > 0)
            {
                if (!role.Active || !role.RoleType.Active)
                {
                    return Result<AddUsersToRoleResponse>.Conflict("The role and its role type must both be active.");
                }

                try
                {
                    foreach (ApplicationUserRole assignment in assignmentsToUpdate)
                    {
                        assignment.Active = true;
                    }

                    if (assignmentsToUpdate.Count > 0)
                    {
                        await _userRoleRepo.UpdateRangeAsync(assignmentsToUpdate);
                    }

                    if (newAssignments.Count > 0)
                    {
                        await _userRoleRepo.AddRangeAsync(newAssignments);
                    }
                }
                catch (DbUpdateException)
                {
                    _logger.LogWarning("A database write conflicted with the bulk assignment for role {RoleId}.", role.Id);
                    return Result<AddUsersToRoleResponse>.Conflict("The role assignments could not be saved.");
                }
            }

            List<string> addedUserIds = newAssignments.Select(x => x.UserId)
                .Concat(assignmentsToUpdate.Select(x => x.UserId)).ToList();

            _logger.LogInformation("Saved {AddedCount} assignments for role {RoleId}; {AlreadyAssignedCount} already existed and {SkippedCount} were skipped.",
                addedUserIds.Count, role.Id, alreadyAssignedUserIds.Count, skipped.Count);
            return Result<AddUsersToRoleResponse>.Success(new AddUsersToRoleResponse { AddedUserIds = addedUserIds, AlreadyAssignedUserIds = alreadyAssignedUserIds, Skipped = skipped });
        });
    }

    public async Task<Result<bool>> RemoveUserFromRole(RemoveUserFromRoleRequest request)
    {
        if (!await PermissionAccess.IsOrganisationAccessValid(request.OrganisationId, _httpContextAccessor, _unitOfWork))
            return Result<bool>.Forbidden(PermissionAccess.PermissionErrorMessage());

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
            ApplicationRole? oldRole = roles.Where(x => x.Id == oldRoleId).SingleOrDefault();
            ApplicationRole? newRole = roles.Where(x => x.Id == newRoleId).SingleOrDefault();

            if (oldRole is null || newRole is null)
            {
                return Result<bool>.NotFound("The previous role or replacement role does not exist.");
            }

            if (oldRole.RoleTypeId != newRole.RoleTypeId)
            {
                return Result<bool>.ValidationError("Both roles must belong to the same role type.");
            }

            if (oldRole.RoleType.Code == AppConstants.RoleTypes.OrganisationCode)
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

                OrganisationMembership? membership = await _membershipRepo.GetSingleByAsync(
                    x => x.OrganisationId == organisationId && x.UserId == user.Id && x.Active);

                if (membership is null)
                {
                    return Result<bool>.NotFound("The active organisation membership does not exist.");
                }

                ApplicationUserRole? userRole = await _userRoleRepo.GetSingleByAsync(
                    x => x.UserId == user.Id && x.OrganisationMembershipId == membership.Id && x.Active, tracking: true);

                if (userRole is null)
                {
                    return Result<bool>.Conflict("The membership does not have the previous role.");
                }

                if (userRole.RoleId == newRole.Id)
                {
                    return Result<bool>.Success(true);
                }

                if (userRole.RoleId != oldRole.Id)
                {
                    return Result<bool>.Conflict("The membership does not have the previous role.");
                }

                if (!newRole.Active || !newRole.RoleType.Active)
                {
                    return Result<bool>.Conflict("The replacement role and its role type must both be active.");
                }

                if (oldRole.Code == AppConstants.Roles.OwnerCode && !await CanReplaceOwners(organisationId, 1))
                {
                    return Result<bool>.Conflict("The organisation must retain an active Owner.");
                }

                userRole.RoleId = newRole.Id;
                await _userRoleRepo.UpdateAsync(userRole);

                await transaction.CommitAsync();
                return Result<bool>.Success(true);
            }

            if (oldRole.RoleType.Code != AppConstants.RoleTypes.PlatformCode || request.OrganisationId is not null)
            {
                return Result<bool>.ValidationError("Platform replacement requires platform roles without an organisation ID.");
            }

            if (string.IsNullOrWhiteSpace(oldRole.Name) || string.IsNullOrWhiteSpace(newRole.Name))
            {
                return Result<bool>.Conflict("Both roles must have a name for Identity assignment.");
            }

            ApplicationUserRole? platformRole = await _userRoleRepo.GetSingleByAsync(
                x => x.UserId == user.Id && x.OrganisationMembershipId == null, tracking: true);

            bool hasOldRole = platformRole?.RoleId == oldRole.Id;

            if (oldRoleId == newRoleId)
            {
                return hasOldRole ? Result<bool>.Success(true) : Result<bool>.Conflict("The user does not have the requested role.");
            }

            bool hasNewRole = platformRole?.RoleId == newRole.Id;

            if (!hasOldRole)
            {
                return hasNewRole ? Result<bool>.Success(true) : Result<bool>.Conflict("The user has neither the previous role nor the replacement role.");
            }

            if (!newRole.Active || (!hasNewRole && !newRole.RoleType.Active))
            {
                return Result<bool>.Conflict("The replacement role and its role type must both be active.");
            }

            try
            {
                platformRole!.RoleId = newRole.Id;
                platformRole.Active = true;

                await _userRoleRepo.UpdateAsync(platformRole);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result<bool>.Conflict("The user changed during role replacement.");
            }
            catch (DbUpdateException)
            {
                return Result<bool>.ValidationError("Role replacement failed.");
            }

            await transaction.CommitAsync();
            _logger.LogInformation("Replaced role {OldRoleId} with role {NewRoleId} for user {UserId}.", oldRole.Id, newRole.Id, user.Id);
            return Result<bool>.Success(true);
        });
    }

    public async Task<Result<RemoveUsersFromRoleResponse>> RemoveUsersFromRole(RemoveUsersFromRoleRequest request)
    {
        if (!await PermissionAccess.IsOrganisationAccessValid(request.OrganisationId, _httpContextAccessor, _unitOfWork))
            return Result<RemoveUsersFromRoleResponse>.Forbidden(PermissionAccess.PermissionErrorMessage());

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
            ApplicationRole? oldRole = roles.Where(x => x.Id == oldRoleId).SingleOrDefault();
            ApplicationRole? newRole = roles.Where(x => x.Id == newRoleId).SingleOrDefault();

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

            if (oldRole.RoleType.Code == AppConstants.RoleTypes.OrganisationCode)
            {
                Result<RemoveUsersFromRoleResponse> result = await ReplaceOrganisationRoles(request, oldRole, newRole, storedUserIds);
                if (result.Value is { UpdatedCount: > 0 })
                {
                    await transaction.CommitAsync();
                }

                return result;
            }

            if (oldRole.RoleType.Code != AppConstants.RoleTypes.PlatformCode || request.OrganisationId is not null)
            {
                return Result<RemoveUsersFromRoleResponse>.ValidationError("Platform replacement requires platform roles without an organisation ID.");
            }

            List<ApplicationUserRole> existingAssignments = await _userRoleRepo.GetQueryable(
                x => userIds.Contains(x.UserId) && x.RoleId == oldRole.Id
                && x.OrganisationMembershipId == null, tracking: true).ToListAsync();

            HashSet<string> processedUserIds = new(StringComparer.OrdinalIgnoreCase);
            List<ApplicationUserRole> assignmentsToUpdate = [];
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

                ApplicationUserRole? userRole = existingAssignments.Where(x => x.UserId == storedUserId).SingleOrDefault();

                if (userRole is null)
                {
                    skipped.Add(new SkippedUserResponse { UserId = userId, Reason = "The user does not have the previous role." });
                    continue;
                }

                assignmentsToUpdate.Add(userRole);
            }

            if (assignmentsToUpdate.Count == 0)
            {
                return Result<RemoveUsersFromRoleResponse>.Success(new RemoveUsersFromRoleResponse { Skipped = skipped });
            }

            if (!newRole.Active || !newRole.RoleType.Active)
            {
                return Result<RemoveUsersFromRoleResponse>.Conflict("The replacement role and its role type must both be active.");
            }

            foreach (ApplicationUserRole userRole in assignmentsToUpdate)
            {
                userRole.RoleId = newRole.Id;
                userRole.Active = true;
            }

            try
            {
                await _userRoleRepo.UpdateRangeAsync(assignmentsToUpdate);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result<RemoveUsersFromRoleResponse>.Conflict("One or more previous role assignments changed during replacement.");
            }

            List<string> updatedUserIds = assignmentsToUpdate.Select(x => x.UserId).ToList();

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
        if (!await PermissionAccess.IsOrganisationAccessValid(request.OrganisationId, _httpContextAccessor, _unitOfWork))
            return Result<List<MenuClaimsResponse>>.Forbidden("You cannot access the requested resource.");

        string roleId = request.RoleId.ToLowerInvariant();

        ApplicationRole? role = await _roleRepo.GetQueryable(x => x.Id == roleId)
            .Include(x => x.RoleType).SingleOrDefaultAsync();

        if (role is null || !role.Active || !role.RoleType.Active)
        {
            return Result<List<MenuClaimsResponse>>.NotFound("The active role does not exist.");
        }

        string? organisationId = null;

        if (role.RoleType.Code == AppConstants.RoleTypes.OrganisationCode)
        {
            if (request.OrganisationId is not null)
            {
                if (!Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationKey))
                {
                    return Result<List<MenuClaimsResponse>>.ValidationError("Provide an organisation ID in hyphenated GUID format.");
                }

                organisationId = organisationKey.ToString();

                if (!await _organisationRepo.GetQueryable(x => x.Id == organisationId && x.Active).AnyAsync())
                {
                    return Result<List<MenuClaimsResponse>>.NotFound("The active organisation does not exist.");
                }
            }
        }
        else if (role.RoleType.Code != AppConstants.RoleTypes.PlatformCode || request.OrganisationId is not null)
        {
            return Result<List<MenuClaimsResponse>>.ValidationError("Platform role claims require a Platform role without an organisation.");
        }

        List<ApplicationRoleClaim> roleClaims = await _roleClaimRepo.GetQueryable(x => x.RoleId == roleId && x.Active)
            .ToListAsync();

        if (roleClaims.Count == 0)
        {
            return Result<List<MenuClaimsResponse>>.Success([]);
        }

        List<string> blacklistedClaims = [];

        if (organisationId != null)
        {
            blacklistedClaims = await _userClaimBlacklistRepo.GetQueryable(x => x.UserId == null
                && x.OrganisationId == organisationId && (x.RoleId == roleId || x.RoleId == null))
                .Select(x => x.Claim)
                .Distinct()
                .ToListAsync();
        }

        List<ApplicationRoleClaim> effectiveRoleClaims = roleClaims
            .Where(x => !blacklistedClaims.Contains(x.ClaimValue!, StringComparer.OrdinalIgnoreCase))
            .ToList();

        string[] effectiveClaimValues = effectiveRoleClaims.Select(x => x.ClaimValue!)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        List<(string MenuId, string Menu, string Claim)> activeMenuClaims = await _menuRepo.GetQueryable(x => x.Active)
            .SelectMany(x => x.MenuClaims)
            .Where(x => x.Active && x.RoleTypeId == role.RoleTypeId && effectiveClaimValues.Contains(x.ClaimValue))
            .OrderBy(x => x.Menu.OrderId).ThenBy(x => x.MenuId).ThenBy(x => x.ClaimValue)
            .Select(x => new ValueTuple<string, string, string>(x.MenuId, x.Menu.Name, x.ClaimValue))
            .ToListAsync();

        List<MenuClaimsResponse> response = activeMenuClaims
            .Where(x => effectiveRoleClaims.Any(claim => claim.ClaimValue == x.Claim
                && (claim.MenuId == null || claim.MenuId == x.MenuId)))
            .GroupBy(x => (x.MenuId, x.Menu))
            .Select(x => new MenuClaimsResponse
            {
                MenuId = x.Key.MenuId,
                Menu = x.Key.Menu,
                Claims = x.Select(claim => claim.Claim).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            }).ToList();

        return Result<List<MenuClaimsResponse>>.Success(response);
    }

    public async Task<Result<List<string>>> GetUserClaims(GetUserClaimsRequest request)
    {
        if (!await PermissionAccess.IsOrganisationAccessValid(request.OrganisationId, _httpContextAccessor, _unitOfWork))
            return Result<List<string>>.Forbidden("You are not authorised to access the specified organisation.");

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

        string? organisationMembershipId = null;

        if (roleType.Code == AppConstants.RoleTypes.OrganisationCode)
        {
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

            OrganisationMembership? organisationMembership = await _membershipRepo.GetQueryable(x => x.OrganisationId == organisationId && x.UserId == user.Id)
                .OrderByDescending(x => x.Active).ThenBy(x => x.Id).FirstOrDefaultAsync();

            if (organisationMembership is null)
            {
                return Result<List<string>>.NotFound("The user does not have a membership in the specified organisation.");
            }

            if (!organisationMembership.Active)
            {
                return Result<List<string>>.ValidationError("The organisation membership is inactive.");
            }

            organisationMembershipId = organisationMembership.Id;
        }
        else if (roleType.Code == AppConstants.RoleTypes.PlatformCode)
        {
            if (request.OrganisationId is not null)
            {
                return Result<List<string>>.ValidationError("An organisation ID cannot be supplied for Platform users.");
            }
        }
        else
        {
            return Result<List<string>>.ValidationError("The role type does not support direct user claims.");
        }

        List<string> activeUserClaims = await _userClaimRepo.GetQueryable(x => x.UserId == user.Id && x.Active && x.OrganisationMembershipId == organisationMembershipId)
            .Select(x => x.ClaimValue!).Distinct().ToListAsync();

        return Result<List<string>>.Success(activeUserClaims);
    }

    public async Task<Result<bool>> UpdateRoleClaims(UpdateRoleClaimsRequest request)
    {
        if (!await PermissionAccess.IsOrganisationAccessValid(null, _httpContextAccessor, _unitOfWork))
            return Result<bool>.Forbidden(PermissionAccess.PermissionErrorMessage());

        if (request.OrganisationId is not null)
        {
            return Result<bool>.ValidationError("An organisation ID cannot be supplied when updating role claims.");
        }

        try
        {
            Result<bool> result = await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

                if (!Guid.TryParseExact(request.RoleId, "D", out Guid roleKey))
                {
                    return Result<bool>.ValidationError("Provide a role ID in hyphenated GUID format.");
                }

                string roleId = roleKey.ToString();

                ApplicationRole? role = await _roleRepo.GetQueryable(x => x.Id == roleId).Include(x => x.RoleType).SingleOrDefaultAsync();
                if (role is null)
                {
                    return Result<bool>.NotFound("The role does not exist.");
                }

                if (!role.Active)
                {
                    return Result<bool>.ValidationError("The role is inactive.");
                }

                if (!role.RoleType.Active)
                {
                    return Result<bool>.ValidationError("The role type is inactive.");
                }

                if (role.RoleTypeId != request.RoleTypeId)
                {
                    return Result<bool>.ValidationError("The specified role type does not match the role's assigned role type.");
                }

                if (role.RoleType.Code != AppConstants.RoleTypes.OrganisationCode
                    && role.RoleType.Code != AppConstants.RoleTypes.PlatformCode)
                {
                    return Result<bool>.ValidationError("The role type does not support claim assignments.");
                }

                if (request.Menus is null)
                {
                    return Result<bool>.ValidationError("Provide a menu list.");
                }

                // Validate and consolidate the requested menus and claims.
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
                        requestedMenu = new MenuClaimsRequest
                        {
                            MenuId = menuId
                        };

                        requestedMenus.Add(requestedMenu);
                    }

                    foreach (string claimValue in menu.Claims)
                    {
                        if (string.IsNullOrWhiteSpace(claimValue) || claimValue.Trim().Length > 128 || claimValue.Any(char.IsControl))
                        {
                            return Result<bool>.ValidationError("Provide a claim value of at most 128 characters with no control characters.");
                        }

                        string trimmedClaimValue = claimValue.Trim();

                        if (!requestedMenu.Claims.Contains(trimmedClaimValue))
                        {
                            requestedMenu.Claims.Add(trimmedClaimValue);
                        }
                    }
                }

                List<string> requestedMenuIds = requestedMenus.Select(x => x.MenuId).ToList();

                if (!requestedMenuIds.Any())
                {
                    await transaction.CommitAsync();

                    return Result<bool>.Success(false);
                }

                List<string> requestedClaimValues = requestedMenus.SelectMany(x => x.Claims).Distinct().ToList();

                List<Menu> menus = await _menuRepo.GetQueryable(x => requestedMenuIds.Contains(x.Id))
                    .Include(x => x.MenuClaims.Where(claim => requestedClaimValues.Contains(claim.ClaimValue))).ToListAsync();

                // Validate the selected menu claims.
                List<MenuClaim> selectedMenuClaims = [];

                foreach (MenuClaimsRequest requestedMenu in requestedMenus)
                {
                    Menu? menu = menus.SingleOrDefault(x => x.Id == requestedMenu.MenuId);

                    if (menu is null)
                    {
                        return Result<bool>.NotFound($"The menu '{requestedMenu.MenuId}' does not exist.");
                    }

                    if (!menu.Active)
                    {
                        return Result<bool>.ValidationError($"The menu '{menu.Id}' is inactive.");
                    }

                    foreach (string claimValue in requestedMenu.Claims)
                    {
                        MenuClaim? menuClaim = menu.MenuClaims.SingleOrDefault(x => x.ClaimValue == claimValue
                            && x.RoleTypeId == role.RoleTypeId);

                        if (menuClaim is null)
                        {
                            return Result<bool>.ValidationError($"The claim '{claimValue}' is not associated with menu '{menu.Id}' for the specified role type.");
                        }

                        if (!menuClaim.Active)
                        {
                            return Result<bool>.ValidationError($"The menu claim '{claimValue}' is inactive.");
                        }

                        selectedMenuClaims.Add(menuClaim);
                    }
                }

                if (!selectedMenuClaims.Any())
                {
                    await transaction.CommitAsync();

                    return Result<bool>.Success(false);
                }

                List<string> selectedMenuIds = selectedMenuClaims.Select(x => x.MenuId).Distinct().ToList();

                List<string> selectedClaimValues = selectedMenuClaims.Select(x => x.ClaimValue).Distinct().ToList();

                // Retrieve existing role claims.
                List<ApplicationRoleClaim> existingRoleClaims = await _roleClaimRepo.GetQueryable(x => x.RoleId == role.Id
                    && (x.MenuId == null || selectedMenuIds.Contains(x.MenuId))
                    && selectedClaimValues.Contains(x.ClaimValue!), tracking: true).ToListAsync();

                List<ApplicationRoleClaim> roleClaimsToAdd = [];
                List<ApplicationRoleClaim> roleClaimsToReactivate = [];

                foreach (MenuClaim menuClaim in selectedMenuClaims)
                {
                    List<ApplicationRoleClaim> matchingRoleClaims = existingRoleClaims
                        .Where(x => x.ClaimValue == menuClaim.ClaimValue && (x.MenuId == null || x.MenuId == menuClaim.MenuId)).ToList();

                    if (matchingRoleClaims.Any(x => x.Active))
                    {
                        continue;
                    }

                    ApplicationRoleClaim? inactiveRoleClaim = matchingRoleClaims.FirstOrDefault(x => x.MenuId == menuClaim.MenuId && !x.Active);

                    if (inactiveRoleClaim is not null)
                    {
                        roleClaimsToReactivate.Add(inactiveRoleClaim);

                        continue;
                    }

                    roleClaimsToAdd.Add(new ApplicationRoleClaim
                    {
                        RoleId = role.Id,
                        MenuId = menuClaim.MenuId,
                        ClaimValue = menuClaim.ClaimValue,
                        Active = true
                    });
                }

                // Reactivate existing role claims.
                foreach (ApplicationRoleClaim roleClaim in roleClaimsToReactivate)
                {
                    roleClaim.Active = true;
                }

                // Add new role claims.
                if (roleClaimsToAdd.Any())
                {
                    _roleClaimRepo.AddRange(roleClaimsToAdd);
                }

                bool hasRoleClaimChanges = roleClaimsToAdd.Any() || roleClaimsToReactivate.Any();

                if (hasRoleClaimChanges)
                {
                    await _unitOfWork.SaveChangesAsync();
                }

                await transaction.CommitAsync();

                return Result<bool>.Success(hasRoleClaimChanges);
            });

            if (result.IsSuccess && result.Value)
            {
                await _cacheService.RemoveByTag(CacheTags.Roles);

                _logger.LogInformation("Updated claims for role {RoleId}.", request.RoleId);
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
        if (!await PermissionAccess.IsOrganisationAccessValid(request.OrganisationId, _httpContextAccessor, _unitOfWork))
            return Result<List<AllUserMenuClaimsResponse>>.Forbidden(PermissionAccess.PermissionErrorMessage());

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

        bool isOrganisation = request.OrganisationId is not null;

        string roleTypeCode = isOrganisation ? AppConstants.RoleTypes.OrganisationCode : AppConstants.RoleTypes.PlatformCode;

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
        string? organisationMembershipId = null;
        string? roleId = null;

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

            OrganisationMembership? organisationMembership = await _membershipRepo.GetQueryable(x => x.UserId == userId && x.OrganisationId == organisationId)
                .OrderByDescending(x => x.Active).ThenBy(x => x.Id).FirstOrDefaultAsync();

            if (organisationMembership is null)
            {
                return Result<List<AllUserMenuClaimsResponse>>.NotFound("The user does not have a membership in the specified organisation.");
            }

            if (!organisationMembership.Active)
            {
                return Result<List<AllUserMenuClaimsResponse>>.ValidationError("The organisation membership is inactive.");
            }

            ApplicationUserRole? userRole = await _userRoleRepo.GetQueryable(x => x.UserId == userId && x.OrganisationMembershipId == organisationMembership.Id)
                .Include(x => x.Role).SingleOrDefaultAsync();

            if (userRole is null || userRole.Role is null)
            {
                return Result<List<AllUserMenuClaimsResponse>>.NotFound("The membership role does not exist.");
            }

            if (!userRole.Active || !userRole.Role.Active)
            {
                return Result<List<AllUserMenuClaimsResponse>>.ValidationError("The membership role is inactive.");
            }

            if (userRole.Role.RoleTypeId != roleType.Id)
            {
                return Result<List<AllUserMenuClaimsResponse>>.ValidationError("The membership role does not belong to the Organisation role type.");
            }

            organisationMembershipId = organisationMembership.Id;
            roleId = userRole.RoleId;
        }
        else
        {
            roleId = await _userRoleRepo.GetQueryable(x => x.UserId == userId && x.OrganisationMembershipId == null
                && x.Active && x.Role.Active && x.Role.RoleTypeId == roleType.Id && x.Role.RoleType.Active)
                .Select(x => x.RoleId).SingleOrDefaultAsync();
        }

        List<ClaimMenuResponse> roleClaims = await _roleClaimRepo.GetQueryable(x => x.RoleId == roleId && x.Active)
            .Select(x => new ClaimMenuResponse
            {
                Claim = x.ClaimValue!,
                MenuId = x.MenuId
            }).ToListAsync();

        List<ClaimMenuResponse> userClaims = await _userClaimRepo.GetQueryable(x => x.UserId == userId && x.Active
            && x.OrganisationMembershipId == organisationMembershipId)
            .Select(x => new ClaimMenuResponse
            {
                Claim = x.ClaimValue!,
                MenuId = x.MenuId
            }).ToListAsync();

        List<ClaimMenuResponse> allClaims = userClaims.Concat(roleClaims)
            .DistinctBy(x => (x.MenuId, x.Claim)).ToList();

        List<string> blacklistedClaims = await _userClaimBlacklistRepo.GetQueryable(x =>
            (x.UserId == userId && x.OrganisationId == null && x.RoleId == null)
            || (organisationId != null && x.OrganisationId == organisationId
                && (
                    (x.UserId == userId && x.RoleId == null)
                    || (x.UserId == null && x.RoleId == roleId)
                    || (x.UserId == null && x.RoleId == null)
                )))
            .Select(x => x.Claim).Distinct().ToListAsync();

        List<Menu> menus = await _menuRepo.GetQueryable(x => x.Active)
            .Include(x => x.MenuClaims.Where(claim => claim.Active && claim.RoleTypeId == roleType.Id))
            .OrderBy(x => x.OrderId).ToListAsync();

        List<AllUserMenuClaimsResponse> response = menus.Select(menu => new AllUserMenuClaimsResponse
        {
            MenuId = menu.Id,
            Menu = menu.Name,
            Claims = menu.MenuClaims.Where(menuClaim =>
                allClaims.Any(x => x.Claim == menuClaim.ClaimValue && (x.MenuId == null || x.MenuId == menu.Id)))
            .Select(menuClaim => new ClaimBlackListResponse
            {
                Claim = menuClaim.ClaimValue,
                BlackListed = blacklistedClaims.Any(x => x.Trim().ToLowerInvariant() == menuClaim.ClaimValue.Trim().ToLowerInvariant())
            }).ToList()
        }).Where(x => x.Claims.Any()).ToList();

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
        List<PermissionResponse> permissions = await _unitOfWork.GetRepository<MenuClaim>().GetQueryable(x => (!request.RoleTypeId.HasValue || x.RoleTypeId == request.RoleTypeId.Value)
            && (!request.Active.HasValue || x.Active == request.Active.Value))
            .OrderBy(x => x.ClaimValue).ThenBy(x => x.Id)
            .Select(x => new PermissionResponse
            {
                Id = x.Id,
                Code = x.ClaimValue,
                Name = x.ClaimValue,
                ClaimValue = x.ClaimValue,
                RoleTypeCode = x.RoleType.Code,
                ReservedForSuperAdmin = x.RoleType.Code == AppConstants.RoleTypes.PlatformCode
                    && AppConstants.Administration.PermissionCodes.Contains(x.ClaimValue),
                Active = x.Active
            }).ToListAsync();

        return Result<List<PermissionResponse>>.Success(permissions);
    }

    public async Task<Result<bool>> UpdateUserClaims(UpdateClaimsRequest request)
    {
        if (!await PermissionAccess.IsOrganisationAccessValid(request.OrganisationId, _httpContextAccessor, _unitOfWork))
            return Result<bool>.Forbidden(PermissionAccess.PermissionErrorMessage());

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

                bool isOrganisation = request.OrganisationId is not null;

                string roleTypeCode = isOrganisation ? AppConstants.RoleTypes.OrganisationCode : AppConstants.RoleTypes.PlatformCode;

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
                string? organisationMembershipId = null;
                string? roleId = null;

                if (isOrganisation)
                {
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

                    OrganisationMembership? organisationMembership = await _membershipRepo.GetQueryable(x => x.UserId == userId && x.OrganisationId == organisationId)
                        .OrderByDescending(x => x.Active).ThenBy(x => x.Id).FirstOrDefaultAsync();

                    if (organisationMembership is null)
                    {
                        return Result<bool>.NotFound("The user does not have a membership in the specified organisation.");
                    }

                    if (!organisationMembership.Active)
                    {
                        return Result<bool>.ValidationError("The organisation membership is inactive.");
                    }

                    ApplicationUserRole? userRole = await _userRoleRepo.GetQueryable(x => x.UserId == userId && x.OrganisationMembershipId == organisationMembership.Id)
                        .Include(x => x.Role).SingleOrDefaultAsync();

                    if (userRole is null || userRole.Role is null)
                    {
                        return Result<bool>.NotFound("The membership role does not exist.");
                    }

                    if (!userRole.Active || !userRole.Role.Active)
                    {
                        return Result<bool>.ValidationError("The membership role is inactive.");
                    }

                    if (userRole.Role.RoleTypeId != roleType.Id)
                    {
                        return Result<bool>.ValidationError("The membership role does not belong to the Organisation role type.");
                    }

                    organisationMembershipId = organisationMembership.Id;
                    roleId = userRole.RoleId;
                }
                else
                {
                    roleId = await _userRoleRepo.GetQueryable(x => x.UserId == userId && x.OrganisationMembershipId == null
                        && x.Active && x.Role.Active && x.Role.RoleTypeId == roleType.Id && x.Role.RoleType.Active)
                        .Select(x => x.RoleId).SingleOrDefaultAsync();
                }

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

                    foreach (string claimValue in requestedMenu.Claims)
                    {
                        if (string.IsNullOrWhiteSpace(claimValue) || claimValue.Trim().Length > 128 || claimValue.Any(char.IsControl))
                        {
                            return Result<bool>.ValidationError("Provide a claim value of at most 128 characters with no control characters.");
                        }
                    }
                }

                List<Menu> menus = await _menuRepo.GetQueryable(x => x.Active || menuIds.Contains(x.Id))
                    .Include(x => x.MenuClaims).OrderBy(x => x.OrderId).ToListAsync();

                // Claims from the request.
                List<ClaimMenuResponse> requestClaims = [];

                foreach (MenuClaimRequest requestedMenu in requestedMenus)
                {
                    string menuId = Guid.Parse(requestedMenu.MenuId).ToString();

                    Menu? menu = menus.SingleOrDefault(x => x.Id == menuId);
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

                        MenuClaim? menuClaim = menu.MenuClaims.SingleOrDefault(x => x.RoleTypeId == roleType.Id && x.ClaimValue == claimValue);
                        if (menuClaim is null)
                        {
                            return Result<bool>.ValidationError($"The claim '{claimValue}' is not associated with menu '{menuId}' for the specified role type.");
                        }

                        if (!menuClaim.Active)
                        {
                            return Result<bool>.ValidationError($"The menu claim '{claimValue}' is inactive.");
                        }

                        if (!requestClaims.Any(x => x.MenuId == menuId && x.Claim == claimValue))
                        {
                            requestClaims.Add(new ClaimMenuResponse
                            {
                                MenuId = menuId,
                                Claim = menuClaim.ClaimValue
                            });
                        }
                    }
                }

                List<ApplicationRoleClaim> assignedRoleClaims = await _roleClaimRepo.GetQueryable(x => x.RoleId == roleId && x.Active)
                    .ToListAsync();

                // Get the effective role claims.
                List<ClaimMenuResponse> roleClaims = menus.Where(x => x.Active)
                    .SelectMany(menu => menu.MenuClaims.Where(menuClaim => menuClaim.Active && menuClaim.RoleTypeId == roleType.Id
                        && assignedRoleClaims.Any(x => x.ClaimValue == menuClaim.ClaimValue && (x.MenuId == null || x.MenuId == menu.Id)))
                        .Select(menuClaim => new ClaimMenuResponse
                        {
                            MenuId = menu.Id,
                            Claim = menuClaim.ClaimValue
                        })).ToList();

                List<ApplicationUserClaim> existingUserClaims = await _userClaimRepo.GetQueryable(x => x.UserId == userId
                    && x.OrganisationMembershipId == organisationMembershipId, tracking: true).ToListAsync();

                // Claims in the request that are not in the role claims.
                List<ClaimMenuResponse> claimsInRequestNotInRole = requestClaims
                    .Where(r => !roleClaims.Any(rc => rc.Claim == r.Claim && rc.MenuId == r.MenuId)).ToList();

                // Claims in the role claims but not in the request.
                List<ClaimMenuResponse> claimsInRoleNotInRequest = roleClaims
                    .Where(rc => !requestClaims.Any(r => r.Claim == rc.Claim))
                    .DistinctBy(x => x.Claim).ToList();

                // Claims in the request that are also in the role claims.
                List<ClaimMenuResponse> claimsInRequestAndRole = requestClaims
                    .Where(rc => roleClaims.Any(r => r.Claim == rc.Claim))
                    .DistinctBy(x => x.Claim).ToList();

                // Get blacklisted claims for the user.
                List<UserClaimBlacklist> roleBlackList = await _userClaimBlacklistRepo.GetQueryable(x => x.UserId == userId
                    && x.OrganisationId == organisationId && x.RoleId == null, tracking: true).ToListAsync();

                // Find matching claims to remove from the blacklist.
                List<UserClaimBlacklist> claimsToRemoveFromBlackList = roleBlackList
                    .Where(blacklisted => claimsInRequestAndRole.Any(rc => rc.Claim == blacklisted.Claim)).ToList();

                // Role claims to blacklist.
                List<UserClaimBlacklist> roleBlacklistToAdd = claimsInRoleNotInRequest
                    .Where(rc => !roleBlackList.Any(x => x.Claim == rc.Claim))
                    .Select(rc => new UserClaimBlacklist
                    {
                        UserId = userId,
                        OrganisationId = organisationId,
                        Claim = rc.Claim,
                        MenuId = rc.MenuId
                    }).ToList();

                // Additional claims to assign directly to the user.
                List<ApplicationUserClaim> claimsToAdd = claimsInRequestNotInRole
                    .Select(rc => new ApplicationUserClaim
                    {
                        UserId = userId,
                        OrganisationMembershipId = organisationMembershipId,
                        ClaimValue = rc.Claim,
                        MenuId = rc.MenuId,
                        Active = true
                    }).ToList();

                // Delete existing direct user claims.
                if (existingUserClaims.Any())
                {
                    await _userClaimRepo.DeleteRangeAsync(existingUserClaims);
                }

                // Delete matching blacklist records.
                if (claimsToRemoveFromBlackList.Any())
                {
                    await _userClaimBlacklistRepo.DeleteRangeAsync(claimsToRemoveFromBlackList);
                }

                // Blacklist role claims omitted from the request.
                if (roleBlacklistToAdd.Any())
                {
                    await _userClaimBlacklistRepo.AddRangeAsync(roleBlacklistToAdd);
                }

                // Add additional user claims.
                if (claimsToAdd.Any())
                {
                    await _userClaimRepo.AddRangeAsync(claimsToAdd);
                }

                await transaction.CommitAsync();

                return Result<bool>.Success(true);
            });

            if (result.IsSuccess && result.Value)
            {
                await _cacheService.RemoveByTag(CacheTags.Roles);

                _logger.LogInformation("Updated user claims for user {UserId} in organisation {OrganisationId}.", request.UserId, request.OrganisationId);
            }

            return result;
        }
        catch (Exception exception) when (IsRoleClaimWriteConflict(exception))
        {
            return Result<bool>.Conflict("User claims changed concurrently. Retry the request.");
        }
    }

    public async Task<Result<bool>> BlacklistOrganisationClaims(OrganisationClaimsBlacklistRequest request)
    {
        if (!await PermissionAccess.IsOrganisationAccessValid(request.OrganisationId, _httpContextAccessor, _unitOfWork))
            return Result<bool>.Forbidden(PermissionAccess.PermissionErrorMessage());

        try
        {
            Result<bool> result = await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

                if (!Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationKey))
                {
                    return Result<bool>.ValidationError("Provide an organisation ID in hyphenated GUID format.");
                }

                string organisationId = organisationKey.ToString();

                Organisation? organisation = await _organisationRepo.GetQueryable(x => x.Id == organisationId).SingleOrDefaultAsync();

                if (organisation is null)
                {
                    return Result<bool>.NotFound("The organisation does not exist.");
                }

                if (!organisation.Active)
                {
                    return Result<bool>.ValidationError("The organisation is inactive.");
                }

                string? roleId = null;

                // Validate the role when restricting claims for a specific organisation role.
                if (request.RoleId is not null)
                {
                    if (!Guid.TryParseExact(request.RoleId, "D", out Guid roleKey))
                    {
                        return Result<bool>.ValidationError("Provide a role ID in hyphenated GUID format.");
                    }

                    roleId = roleKey.ToString();

                    ApplicationRole? role = await _roleRepo.GetQueryable(x => x.Id == roleId).Include(x => x.RoleType).SingleOrDefaultAsync();

                    if (role is null)
                    {
                        return Result<bool>.NotFound("The role does not exist.");
                    }

                    if (!role.Active)
                    {
                        return Result<bool>.ValidationError("The role is inactive.");
                    }

                    if (!role.RoleType.Active)
                    {
                        return Result<bool>.ValidationError("The role type is inactive.");
                    }

                    if (role.RoleType.Code != AppConstants.RoleTypes.OrganisationCode)
                    {
                        return Result<bool>.ValidationError("The specified role is not an organisation role.");
                    }
                }

                if (request.Claims is null)
                {
                    return Result<bool>.ValidationError("Provide a claim list.");
                }

                // Validate and consolidate the requested claims.
                List<string> requestedClaims = [];

                foreach (string claimValue in request.Claims)
                {
                    if (string.IsNullOrWhiteSpace(claimValue) || claimValue.Trim().Length > 128 || claimValue.Any(char.IsControl))
                    {
                        return Result<bool>.ValidationError("Provide a claim value of at most 128 characters with no control characters.");
                    }

                    string trimmedClaimValue = claimValue.Trim();

                    if (!requestedClaims.Contains(trimmedClaimValue))
                    {
                        requestedClaims.Add(trimmedClaimValue);
                    }
                }

                if (!requestedClaims.Any())
                {
                    await transaction.CommitAsync();

                    return Result<bool>.Success(false);
                }

                // Retrieve active organisation menu claims.
                List<string> organisationClaims = await _unitOfWork.GetRepository<MenuClaim>().GetQueryable(x => x.Active
                    && x.Menu.Active
                    && x.RoleType.Active
                    && x.RoleType.Code == AppConstants.RoleTypes.OrganisationCode
                    && requestedClaims.Contains(x.ClaimValue))
                    .Select(x => x.ClaimValue).Distinct().ToListAsync();

                // Validate the requested claims against the organisation claim catalogue.
                foreach (string claimValue in requestedClaims)
                {
                    if (!organisationClaims.Any(x => x == claimValue))
                    {
                        return Result<bool>.ValidationError($"The claim '{claimValue}' is not an active organisation claim.");
                    }
                }

                // Retrieve existing blacklist records for the specified organisation and role scope.
                List<UserClaimBlacklist> existingBlacklistedClaims = await _userClaimBlacklistRepo.GetQueryable(x => x.OrganisationId == organisationId
                    && x.RoleId == roleId
                    && x.UserId == null
                    && requestedClaims.Contains(x.Claim))
                .ToListAsync();

                // Identify claims that have not already been blacklisted.
                List<UserClaimBlacklist> claimsToBlacklist = requestedClaims
                    .Where(claim => !existingBlacklistedClaims.Any(x => x.Claim == claim))
                    .Select(claim => new UserClaimBlacklist
                    {
                        OrganisationId = organisationId,
                        RoleId = roleId,
                        UserId = null,
                        Claim = claim
                    }).ToList();

                // Add new blacklist records.
                if (claimsToBlacklist.Any())
                {
                    await _userClaimBlacklistRepo.AddRangeAsync(claimsToBlacklist);
                }

                await transaction.CommitAsync();

                return Result<bool>.Success(claimsToBlacklist.Any());
            });

            if (result.IsSuccess && result.Value)
            {
                await _cacheService.RemoveByTag(CacheTags.Roles);

                _logger.LogInformation("Blacklisted claims for organisation {OrganisationId} and role {RoleId}.",
                    request.OrganisationId, request.RoleId);
            }

            return result.IsSuccess ? Result<bool>.Success(true) : result;
        }
        catch (Exception exception) when (IsRoleClaimWriteConflict(exception))
        {
            return Result<bool>.Conflict("Organisation claim blacklist changed concurrently. Retry the request.");
        }
    }

    public async Task<Result<bool>> RemoveOrganisationClaimsBlacklist(OrganisationClaimsBlacklistRequest request)
    {
        if (!await PermissionAccess.IsOrganisationAccessValid(request.OrganisationId, _httpContextAccessor, _unitOfWork))
            return Result<bool>.Forbidden(PermissionAccess.PermissionErrorMessage());

        try
        {
            Result<bool> result = await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

                if (!Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationKey))
                {
                    return Result<bool>.ValidationError("Provide an organisation ID in hyphenated GUID format.");
                }

                string organisationId = organisationKey.ToString();

                Organisation? organisation = await _organisationRepo.GetQueryable(x => x.Id == organisationId).SingleOrDefaultAsync();

                if (organisation is null)
                {
                    return Result<bool>.NotFound("The organisation does not exist.");
                }

                string? roleId = null;

                // Validate the role when removing restrictions for a specific organisation role.
                if (request.RoleId is not null)
                {
                    if (!Guid.TryParseExact(request.RoleId, "D", out Guid roleKey))
                    {
                        return Result<bool>.ValidationError("Provide a role ID in hyphenated GUID format.");
                    }

                    roleId = roleKey.ToString();

                    ApplicationRole? role = await _roleRepo.GetQueryable(x => x.Id == roleId).Include(x => x.RoleType).SingleOrDefaultAsync();
                    if (role is null)
                    {
                        return Result<bool>.NotFound("The role does not exist.");
                    }

                    if (role.RoleType.Code != AppConstants.RoleTypes.OrganisationCode)
                    {
                        return Result<bool>.ValidationError("The specified role is not an organisation role.");
                    }
                }

                if (request.Claims is null)
                {
                    return Result<bool>.ValidationError("Provide a claim list.");
                }

                // Validate and consolidate the requested claims.
                List<string> requestedClaims = [];

                foreach (string claimValue in request.Claims)
                {
                    if (string.IsNullOrWhiteSpace(claimValue) || claimValue.Trim().Length > 128 || claimValue.Any(char.IsControl))
                    {
                        return Result<bool>.ValidationError("Provide a claim value of at most 128 characters with no control characters.");
                    }

                    string trimmedClaimValue = claimValue.Trim();

                    if (!requestedClaims.Contains(trimmedClaimValue))
                    {
                        requestedClaims.Add(trimmedClaimValue);
                    }
                }

                if (!requestedClaims.Any())
                {
                    await transaction.CommitAsync();

                    return Result<bool>.Success(false);
                }

                // Retrieve blacklist records for the specified organisation and role scope.
                List<UserClaimBlacklist> blacklistedClaims = await _userClaimBlacklistRepo.GetQueryable(x => x.OrganisationId == organisationId
                    && x.RoleId == roleId
                    && x.UserId == null
                    && requestedClaims.Contains(x.Claim), tracking: true).ToListAsync();

                // Remove existing blacklist records.
                if (blacklistedClaims.Any())
                {
                    await _userClaimBlacklistRepo.DeleteRangeAsync(blacklistedClaims);
                }

                await transaction.CommitAsync();

                return Result<bool>.Success(blacklistedClaims.Any());
            });

            if (result.IsSuccess && result.Value)
            {
                await _cacheService.RemoveByTag(CacheTags.Roles);

                _logger.LogInformation("Removed blacklisted claims for organisation {OrganisationId} and role {RoleId}.", request.OrganisationId, request.RoleId);
            }

            return result.IsSuccess ? Result<bool>.Success(true) : result;
        }
        catch (Exception exception) when (IsRoleClaimWriteConflict(exception))
        {
            return Result<bool>.Conflict("Organisation claim blacklist changed concurrently. Retry the request.");
        }
    }

    private static bool IsRoleClaimWriteConflict(Exception exception) => exception switch
    {
        SqlException { Number: 1205 or 2601 or 2627 } => true,
        DbUpdateConcurrencyException => true,
        AggregateException aggregate => aggregate.InnerExceptions.Any(IsRoleClaimWriteConflict),
        { InnerException: Exception inner } => IsRoleClaimWriteConflict(inner),
        _ => false
    };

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
                tracking: true);

            Dictionary<string, OrganisationMembership> membershipsByUser = memberships.GroupBy(x => x.UserId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(x => x.Key, x => x.First(), StringComparer.OrdinalIgnoreCase);

            List<string> membershipIds = membershipsByUser.Values.Select(x => x.Id).ToList();

            List<ApplicationUserRole> userRoles = await _userRoleRepo.GetQueryable(
                x => x.OrganisationMembershipId != null && membershipIds.Contains(x.OrganisationMembershipId), tracking: true)
                .Include(x => x.Role).ToListAsync();

            HashSet<string> processedUserIds = new(StringComparer.OrdinalIgnoreCase);
            List<OrganisationMembership> membershipsToAdd = [];
            List<OrganisationMembership> membershipsToUpdate = [];
            List<ApplicationUserRole> userRolesToAdd = [];
            List<ApplicationUserRole> userRolesToUpdate = [];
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
                    membership = new OrganisationMembership
                    {
                        OrganisationId = organisationId,
                        UserId = storedUserId
                    };

                    membershipsToAdd.Add(membership);

                    userRolesToAdd.Add(new ApplicationUserRole
                    {
                        UserId = storedUserId,
                        RoleId = role.Id,
                        OrganisationMembershipId = membership.Id,
                        Active = true
                    });
                }
                else
                {
                    ApplicationUserRole? userRole = userRoles.Where(x => x.OrganisationMembershipId == membership.Id).SingleOrDefault();

                    if (membership.Active && userRole is { Active: true } && userRole.RoleId == role.Id)
                    {
                        alreadyAssignedUserIds.Add(storedUserId);
                        continue;
                    }

                    membershipsToUpdate.Add(membership);

                    if (userRole is null)
                    {
                        userRolesToAdd.Add(new ApplicationUserRole
                        {
                            UserId = storedUserId,
                            RoleId = role.Id,
                            OrganisationMembershipId = membership.Id,
                            Active = true
                        });
                    }
                    else
                    {
                        userRolesToUpdate.Add(userRole);
                    }
                }

                addedUserIds.Add(storedUserId);
            }

            if (addedUserIds.Count > 0 && (!role.Active || !role.RoleType.Active))
            {
                return Result<AddUsersToRoleResponse>.Conflict("The role and its role type must both be active.");
            }

            int ownerCount = role.Code == AppConstants.Roles.OwnerCode ? 0
                : userRolesToUpdate.Count(x => x.Active && x.Role.Code == AppConstants.Roles.OwnerCode
                    && membershipsToUpdate.Any(m => m.Id == x.OrganisationMembershipId && m.Active));

            bool requiresTransaction = addedUserIds.Count > 0;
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
                    membership.Active = true;
                }

                await _membershipRepo.UpdateRangeAsync(membershipsToUpdate);
            }

            if (membershipsToAdd.Count > 0)
            {
                await _membershipRepo.AddRangeAsync(membershipsToAdd);
            }

            if (userRolesToUpdate.Count > 0)
            {
                foreach (ApplicationUserRole userRole in userRolesToUpdate)
                {
                    userRole.RoleId = role.Id;
                    userRole.Active = true;
                }

                await _userRoleRepo.UpdateRangeAsync(userRolesToUpdate);
            }

            if (userRolesToAdd.Count > 0)
            {
                await _userRoleRepo.AddRangeAsync(userRolesToAdd);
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

        Dictionary<string, ApplicationUserRole> userRoles = await _userRoleRepo.GetQueryable(
            x => x.OrganisationMembershipId != null
            && x.OrganisationMembership!.OrganisationId == organisationId
            && x.OrganisationMembership.Active
            && x.Active
            && x.RoleId == oldRole.Id
            && userIds.Contains(x.UserId), tracking: true)
            .ToDictionaryAsync(x => x.UserId, StringComparer.OrdinalIgnoreCase);

        HashSet<string> processedUserIds = new(StringComparer.OrdinalIgnoreCase);
        List<ApplicationUserRole> userRolesToUpdate = [];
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
            else if (!userRoles.TryGetValue(userId, out ApplicationUserRole? userRole))
            {
                reason = "The user does not have the previous role in this organisation.";
            }
            else
            {
                userRolesToUpdate.Add(userRole);
                continue;
            }

            skipped.Add(new SkippedUserResponse { UserId = userId, Reason = reason });
        }

        if (userRolesToUpdate.Count == 0)
        {
            return Result<RemoveUsersFromRoleResponse>.Success(new RemoveUsersFromRoleResponse { Skipped = skipped });
        }

        if (!newRole.Active || !newRole.RoleType.Active)
        {
            return Result<RemoveUsersFromRoleResponse>.Conflict("The replacement role and its role type must both be active.");
        }

        if (oldRole.Code == AppConstants.Roles.OwnerCode && !await CanReplaceOwners(organisationId, userRolesToUpdate.Count))
        {
            return Result<RemoveUsersFromRoleResponse>.Conflict("The organisation must retain an active Owner.");
        }

        foreach (ApplicationUserRole userRole in userRolesToUpdate)
        {
            userRole.RoleId = newRole.Id;
        }

        await _userRoleRepo.UpdateRangeAsync(userRolesToUpdate);

        List<string> updatedUserIds = userRolesToUpdate.Select(x => x.UserId).ToList();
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
        return ownerCount == 0 || (_unitOfWork.HasSerializableTransaction && await _userRoleRepo.CountAsync(
            x => x.OrganisationMembershipId != null
            && x.OrganisationMembership!.OrganisationId == organisationId
            && x.OrganisationMembership.Active
            && x.Active
            && x.Role.Code == AppConstants.Roles.OwnerCode) > ownerCount);
    }


    private IQueryable<string> GetRoleIdsWithActiveAssignments(string[] roleIds)
    {
        IQueryable<string> userRoles = _userRoleRepo.GetQueryable(x => roleIds.Contains(x.RoleId) && x.Active
            && ((x.OrganisationMembershipId == null && x.User.Active)
            || (x.OrganisationMembershipId != null && x.OrganisationMembership!.Active))).Select(x => x.RoleId);

        return userRoles.Distinct();
    }

    private IQueryable<string> GetDependentRoleIds(string[] roleIds)
    {
        IQueryable<string> userRoles = _userRoleRepo.GetQueryable(x => roleIds.Contains(x.RoleId)).Select(x => x.RoleId);

        IQueryable<string> roleClaims = _roleClaimRepo.GetQueryable(x => roleIds.Contains(x.RoleId)).Select(x => x.RoleId);

        return userRoles.Union(roleClaims);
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

    private static bool IsReservedRole(string name, string code) => AppConstants.Roles.Reserved.Any(x =>
        string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase) || string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase))
        || string.Equals(code, AppConstants.UserTypes.CustomerCode, StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, AppConstants.UserTypes.CustomerCode, StringComparison.OrdinalIgnoreCase);
}
