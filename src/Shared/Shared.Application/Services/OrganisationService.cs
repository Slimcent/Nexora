using AutoMapper;
using AutoMapper.QueryableExtensions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nexora.Data.Interfaces;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.QRManager;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Extensions;
using Nexora.Models.Results;
using Shared.Application.Extensions;
using Shared.Application.Interfaces;
using System.Globalization;
using Nexora.Data.Pagination;
using Nexora.Models.Pagination;
using System.Data;

namespace Shared.Application.Services;

public sealed class OrganisationService : IOrganisationService
{
    private readonly IServiceFactory _serviceFactory;
    private readonly ILogger<OrganisationService> _logger;
    private readonly IRepository<OrganisationMembership> _membershipRepo;
    private readonly IMapper _mapper;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public OrganisationService(IServiceFactory serviceFactory)
    {
        _serviceFactory = serviceFactory;
        _logger = serviceFactory.GetService<ILogger<OrganisationService>>();
        _mapper = serviceFactory.GetService<IMapper>();
        _unitOfWork = serviceFactory.GetService<IUnitOfWork>();
        _membershipRepo = _unitOfWork.GetRepository<OrganisationMembership>();
        _httpContextAccessor = serviceFactory.GetService<IHttpContextAccessor>();
    }

    public async Task<Result<string>> CreateOrganisation(CreateOrganisationRequest request)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Name))
        {
            return Result<string>.ValidationError("Provide an organisation name.");
        }

        ApplicationRole? owner = await _unitOfWork.GetRepository<ApplicationRole>().GetQueryable(x => x.Code == AppConstants.Roles.OwnerCode)
            .Include(x => x.RoleType).SingleOrDefaultAsync();
        if (owner is null)
        {
            return Result<string>.NotFound("The organisation Owner role does not exist.");
        }

        if (!IsActiveOwner(owner))
        {
            return Result<string>.ValidationError("An active Organisation Owner role is required.");
        }

        UserType? userType = await _unitOfWork.GetRepository<UserType>().GetSingleByAsync(x => x.Code == AppConstants.UserTypes.CustomerCode && x.Active);
        if (userType is null)
        {
            return Result<string>.ValidationError("An active Customer user type is required.");
        }

        Plan? plan = await _unitOfWork.GetRepository<Plan>().GetQueryable(x => x.Code == AppConstants.Plans.FreeCode)
            .Include(x => x.Entitlement).SingleOrDefaultAsync();
        if (plan is not { Active: true })
        {
            return Result<string>.Conflict("An active FREE plan is required to register an organisation.");
        }

        if (plan.Entitlement is not { Active: true })
        {
            return Result<string>.Conflict("The FREE plan does not have an active entitlement.");
        }

        SubscriptionStatus? status = await _unitOfWork.GetRepository<SubscriptionStatus>().GetSingleByAsync(x => x.Code == AppConstants.SubscriptionStatuses.ActiveCode && x.Active);
        if (status is null)
        {
            return Result<string>.Conflict("An active subscription status is required to register an organisation.");
        }

        CreateUserRequest account = _mapper.Map<CreateUserRequest>(request);
        account.UserTypeId = checked((int)userType.Id);
        account.RoleId = owner.Id;
        Organisation? organisation = null;

        Result<string> userResult = await _serviceFactory.GetService<IUserService>().CreateUser(account, (user, currentRole, currentType) =>
        {
            if (!IsActiveOwner(currentRole) || currentType.Code != AppConstants.UserTypes.CustomerCode)
            {
                return Result<bool>.ValidationError("An active Organisation Owner role and Customer user type are required.");
            }

            organisation = _mapper.Map<Organisation>(request);
            OrganisationMembership membership = new()
            {
                Organisation = organisation,
                Active = true,
                IsCurrent = true
            };
            user.OrganisationMemberships.Add(membership);

            user.UserRoles.Add(new ApplicationUserRole
            {
                RoleId = currentRole.Id,
                OrganisationMembershipId = membership.Id,
                OrganisationMembership = membership,
                Active = true
            });

            organisation.Subscriptions.Add(new Subscription
            {
                PlanId = plan.Id,
                SubscriptionStatusId = status.Id,
                IsCurrent = true,
                StartsAt = DateTimeOffset.UtcNow,
                EndsAt = null,
                Active = true
            });

            organisation.QrUsage = new OrganisationQrUsage { StaticCount = 0, DynamicCount = 0, Active = true };

            return Result<bool>.Success(true);
        });

        if (!userResult.IsSuccess)
        {
            return Result<string>.FromFailure(userResult);
        }

        string organisationId = organisation!.Id;
        _logger.LogInformation("Organisation {OrganisationId} was registered.", organisationId);
        return Result<string>.Created(organisationId);
    }

    public async Task<Result<string>> UpdateOrganisation(UpdateOrganisationRequest request)
    {
        if (request is null)
        {
            return Result<string>.ValidationError("Provide organisation information.");
        }

        if (!Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationId))
        {
            return Result<string>.ValidationError("Provide an organisation ID in hyphenated GUID format.");
        }

        if (!await PermissionAccess.IsOrganisationAccessValid(request.OrganisationId, _httpContextAccessor, _unitOfWork))
            return Result<string>.Forbidden(PermissionAccess.PermissionErrorMessage());

        return await _unitOfWork.ExecuteWithStrategyAsync(async () =>
        {
            await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.ReadCommitted);
            string id = organisationId.ToString();
            Organisation? organisation = await _unitOfWork.GetRepository<Organisation>().GetQueryable(x => x.Id == id, tracking: true).SingleOrDefaultAsync();
            if (organisation is null)
            {
                return Result<string>.NotFound("The organisation does not exist.");
            }

            _mapper.Map(request, organisation);
            await _unitOfWork.SaveChangesAsync();
            await transaction.CommitAsync();
            _logger.LogInformation("Updated organisation {OrganisationId}.", organisation.Id);
            return Result<string>.Success(organisation.Id);
        });
    }

    public async Task<Result<string>> ToggleOrganisationStatus(ToggleOrganisationStatusRequest request)
    {
        if (request is null || !Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationId))
        {
            return Result<string>.ValidationError("Provide an organisation ID in hyphenated GUID format.");
        }

        if (!await PermissionAccess.IsOrganisationAccessValid(request.OrganisationId, _httpContextAccessor, _unitOfWork))
            return Result<string>.Forbidden(PermissionAccess.PermissionErrorMessage());

        try
        {
            return await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
                string id = organisationId.ToString();
                Organisation? organisation = await _unitOfWork.GetRepository<Organisation>().GetSingleByAsync(x => x.Id == id, tracking: true);
                if (organisation is null)
                {
                    return Result<string>.NotFound("The organisation does not exist.");
                }

                organisation.Active = !organisation.Active;
                await _unitOfWork.SaveChangesAsync();
                await transaction.CommitAsync();
                _logger.LogInformation("Toggled organisation {OrganisationId} to active status {Active}.", organisation.Id, organisation.Active);
                return Result<string>.Success(organisation.Id);
            });
        }
        catch (Exception exception) when (exception is DbUpdateConcurrencyException || exception.GetBaseException() is SqlException { Number: 1205 }
            || exception is AggregateException aggregate && aggregate.Flatten().InnerExceptions.Any(x => x.GetBaseException() is SqlException { Number: 1205 }))
        {
            return Result<string>.Conflict("A concurrent write conflicted with the organisation status toggle.");
        }
    }

    public async Task<Result<OrganisationDetailsResponse>> GetOrganisation(GetOrganisationRequest request)
    {
        if (request is null)
        {
            return Result<OrganisationDetailsResponse>.ValidationError("Provide an organisation ID.");
        }

        if (!Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationId))
        {
            return Result<OrganisationDetailsResponse>.ValidationError("Provide an organisation ID in hyphenated GUID format.");
        }

        if (!await PermissionAccess.IsOrganisationAccessValid(request.OrganisationId, _httpContextAccessor, _unitOfWork))
            return Result<OrganisationDetailsResponse>.Forbidden(PermissionAccess.PermissionErrorMessage());

        string id = organisationId.ToString("D");
        OrganisationDetailsResponse? organisation = await _unitOfWork.GetRepository<Organisation>().GetQueryable(x => x.Id == id)
            .ProjectTo<OrganisationDetailsResponse>(_mapper.ConfigurationProvider).SingleOrDefaultAsync();

        if (organisation is null)
        {
            return Result<OrganisationDetailsResponse>.NotFound("The organisation does not exist.");
        }

        organisation.Members = await _serviceFactory.GetService<IUnitOfWork>().GetRepository<ApplicationUserRole>()
            .GetQueryable(x => x.OrganisationMembershipId != null && x.OrganisationMembership!.OrganisationId == id)
            .OrderBy(x => x.User.LastName).ThenBy(x => x.User.FirstName).ThenBy(x => x.OrganisationMembershipId)
            .ProjectTo<OrganisationMemberResponse>(_mapper.ConfigurationProvider).ToListAsync();

        int activeMembers = organisation.Members.Count(x => x.MembershipActive);

        organisation.MembershipStatistics = new OrganisationMembershipStatistics(organisation.Members.Count, activeMembers,
            organisation.Members.Count - activeMembers,
            organisation.Members.Count(x => x.RoleCode == AppConstants.Roles.OwnerCode),
            organisation.Members.Count(x => x.RoleCode == AppConstants.Roles.AdminCode),
            organisation.Members.Count(x => x.RoleCode == AppConstants.Roles.MemberCode));

        organisation.CurrentSubscription = await _unitOfWork.GetRepository<Subscription>().GetQueryable(x => x.OrganisationId == id && x.IsCurrent)
            .ProjectTo<OrganisationSubscriptionResponse>(_mapper.ConfigurationProvider).SingleOrDefaultAsync();

        if (organisation.QrUsage is not null)
        {
            organisation.QrUsage.MaxStaticQrCodes = organisation.CurrentSubscription?.Entitlement?.MaxStaticQrCodes;
            organisation.QrUsage.MaxDynamicQrCodes = organisation.CurrentSubscription?.Entitlement?.MaxDynamicQrCodes;
        }

        return Result<OrganisationDetailsResponse>.Success(organisation);
    }

    public async Task<Result<List<UserOrganisationResponse>>> GetUserOrganisations(string? userId = null)
    {
        userId ??= _httpContextAccessor.HttpContext?.User.GetUserId();

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result<List<UserOrganisationResponse>>.Unauthorized("The user could not be identified.");
        }

        ApplicationUser? user = await _serviceFactory.GetService<IUnitOfWork>().GetRepository<ApplicationUser>().GetSingleByAsync(x => x.Id == userId && x.Active, include: x => x.Include(x => x.UserType));
        if (user?.UserType is not { Active: true })
        {
            return Result<List<UserOrganisationResponse>>.Forbidden("The user account or user type is inactive.");
        }

        if (user.UserType.Code != AppConstants.UserTypes.CustomerCode)
        {
            return Result<List<UserOrganisationResponse>>.Forbidden("The specified user is not a customer.");
        }

        // Retrieve the customer's eligible organisation memberships and assigned roles.
        List<UserOrganisationResponse> organisations = await _serviceFactory.GetService<IUnitOfWork>()
            .GetRepository<ApplicationUserRole>().GetQueryable(x => x.UserId == userId
                && x.OrganisationMembershipId != null && x.Active
                && x.OrganisationMembership!.Active
                && x.OrganisationMembership.Organisation.Active
                && x.Role.Active && x.Role.RoleType.Active
                && x.Role.RoleType.Code == AppConstants.RoleTypes.OrganisationCode)
            .OrderByDescending(x => x.OrganisationMembership!.IsCurrent)
            .ThenBy(x => x.OrganisationMembership!.Organisation.Name)
            .ThenBy(x => x.OrganisationMembership!.OrganisationId)
            .ProjectTo<UserOrganisationResponse>(_mapper.ConfigurationProvider)
            .ToListAsync();

        _logger.LogDebug("Retrieved {OrganisationCount} organisations for user {UserId}.", organisations.Count, userId);

        return Result<List<UserOrganisationResponse>>.Success(organisations);
    }

    public async Task<Result<LoggedInUserResponse>> SelectOrganisation(GetOrganisationRequest request)
    {
        string? userId = _httpContextAccessor.HttpContext?.User.GetUserId();

        if (string.IsNullOrWhiteSpace(userId))
            return Result<LoggedInUserResponse>.Unauthorized("The authenticated user could not be identified.");

        return await _unitOfWork.ExecuteWithStrategyAsync(async () =>
        {
            await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

            ApplicationUser? user = await _serviceFactory.GetService<IUnitOfWork>().GetRepository<ApplicationUser>()
                .GetSingleByAsync(x => x.Id == userId && x.Active, include: x => x.Include(x => x.UserType));

            if (user?.UserType is not { Active: true })
            {
                return Result<LoggedInUserResponse>.Forbidden("The user account or user type is inactive.");
            }

            if (user.UserType.Code != AppConstants.UserTypes.CustomerCode)
            {
                return Result<LoggedInUserResponse>.Forbidden("The specified user is not a customer.");
            }

            if (await _serviceFactory.GetService<UserManager<ApplicationUser>>().IsLockedOutAsync(user))
            {
                return Result<LoggedInUserResponse>.Forbidden("The user account is locked.");
            }

            // Retrieve the role assigned to the requested organisation membership.
            ApplicationUserRole? userRole = await _serviceFactory.GetService<IUnitOfWork>().GetRepository<ApplicationUserRole>()
                .GetSingleByAsync(x => x.UserId == userId && x.Active && x.OrganisationMembershipId != null
                    && x.OrganisationMembership!.OrganisationId == request.OrganisationId
                    && x.OrganisationMembership.Active && x.OrganisationMembership.Organisation.Active
                    && x.Role.Active && x.Role.RoleType.Active
                    && x.Role.RoleType.Code == AppConstants.RoleTypes.OrganisationCode,
                    tracking: true,
                    include: x => x.Include(x => x.OrganisationMembership)
                        .Include(x => x.Role).ThenInclude(x => x.RoleClaims));

            if (userRole?.OrganisationMembership is null)
            {
                return Result<LoggedInUserResponse>.Forbidden("The user does not have an active membership and role in the specified organisation.");
            }

            OrganisationMembership selectedMembership = userRole.OrganisationMembership;

            if (!selectedMembership.IsCurrent)
            {
                // Retrieve previously selected organisation memberships.
                List<OrganisationMembership> currentMemberships = await _membershipRepo.GetQueryable(x => x.UserId == userId
                    && x.IsCurrent, tracking: true).ToListAsync();

                // Clear previous organisation selections.
                if (currentMemberships.Any())
                {
                    foreach (OrganisationMembership membership in currentMemberships)
                    {
                        membership.IsCurrent = false;
                    }

                    await _membershipRepo.UpdateRangeAsync(currentMemberships);
                }

                // Set the selected organisation membership as current.
                selectedMembership.IsCurrent = true;

                await _membershipRepo.UpdateAsync(selectedMembership);
            }

            // Generate the authentication response for the selected organisation.
            Result<LoggedInUserResponse> response = await _serviceFactory.GetService<IUserService>().GenerateUserSession(user, userRole);
            if (!response.IsSuccess)
            {
                return response;
            }

            await transaction.CommitAsync();

            _logger.LogInformation("User {UserId} selected organisation {OrganisationId}.", userId, request.OrganisationId);

            return response;
        });
    }

    public async Task<Result<PagedResponse<OrganisationResponse>>> GetOrganisations(GetOrganisationsRequest request)
    {
        if (request is null)
        {
            return Result<PagedResponse<OrganisationResponse>>.ValidationError("Provide a valid organisation request.");
        }

        _logger.LogDebug("Retrieving organisations.");

        IQueryable<Organisation> query = _unitOfWork.GetRepository<Organisation>().GetQueryable();

        if (!string.IsNullOrWhiteSpace(request.SearchTerm))
        {
            string searchTerm = request.SearchTerm.Trim();
            query = query.Where(x => x.Name.Contains(searchTerm));
        }

        if (request.Active.HasValue)
        {
            query = query.Where(x => x.Active == request.Active.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.PlanId))
        {
            query = query.Where(x => x.Subscriptions.Any(s => s.IsCurrent && s.PlanId == request.PlanId));
        }

        if (request.SubscriptionStatusId.HasValue)
        {
            query = query.Where(x => x.Subscriptions.Any(s => s.IsCurrent && s.SubscriptionStatusId == request.SubscriptionStatusId.Value));
        }

        if (!string.IsNullOrWhiteSpace(request.StartDate))
        {
            DateTime startDate = DateTime.ParseExact(request.StartDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            query = query.Where(x => x.CreatedAt >= startDate);
        }

        if (!string.IsNullOrWhiteSpace(request.EndDate))
        {
            DateTime endDate = DateTime.ParseExact(request.EndDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            query = query.Where(x => x.CreatedAt <= endDate.Date.AddTicks(TimeSpan.TicksPerDay - 1));
        }

        PagedList<Organisation> organisations = await query.Include(x => x.Subscriptions.Where(s => s.IsCurrent)).ThenInclude(x => x.Plan)
            .Include(x => x.Subscriptions.Where(s => s.IsCurrent)).ThenInclude(x => x.Status)
            .GetPagedItems(request, x => x.Id, x => x.OrderByDescending(o => o.CreatedAt));

        PagedResponse<OrganisationResponse> response = _mapper.Map<PagedResponse<OrganisationResponse>>(organisations);

        List<OrganisationResponse> organisationResponses = response.Items?.ToList() ?? [];
        response.Items = organisationResponses;

        if (organisationResponses.Count == 0)
        {
            return Result<PagedResponse<OrganisationResponse>>.Success(response);
        }

        List<string> organisationIds = organisationResponses.Select(x => x.OrganisationId).ToList();

        List<OrganisationMemberResponse> members = await _unitOfWork.GetRepository<ApplicationUserRole>()
            .GetQueryable(x => x.OrganisationMembershipId != null && organisationIds.Contains(x.OrganisationMembership!.OrganisationId))
            .OrderBy(x => x.User.LastName).ThenBy(x => x.User.FirstName).ThenBy(x => x.OrganisationMembershipId)
            .ProjectTo<OrganisationMemberResponse>(_mapper.ConfigurationProvider).ToListAsync();

        // Assign members to their respective organisations.
        foreach (OrganisationResponse organisation in organisationResponses)
        {
            organisation.Members = members.Where(x => x.OrganisationId == organisation.OrganisationId).ToList();
            organisation.TotalMembers = organisation.Members.Count;
            organisation.ActiveMembers = organisation.Members.Count(x => x.MembershipActive);
        }

        _logger.LogDebug("Retrieved {OrganisationCount} organisations.", organisationResponses.Count);

        return Result<PagedResponse<OrganisationResponse>>.Success(response);
    }

    public async Task<Result<PagedResponse<OrganisationMemberResponse>>> GetOrganisationMembers(GetOrganisationMembersRequest request)
    {
        if (request is null || !Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationId))
        {
            return Result<PagedResponse<OrganisationMemberResponse>>.ValidationError("Provide an organisation ID in hyphenated GUID format.");
        }

        if (!await PermissionAccess.IsOrganisationAccessValid(request.OrganisationId, _httpContextAccessor, _unitOfWork))
            return Result<PagedResponse<OrganisationMemberResponse>>.Forbidden(PermissionAccess.PermissionErrorMessage());

        string id = organisationId.ToString("D");

        if (!await _unitOfWork.GetRepository<Organisation>().GetQueryable(x => x.Id == id).AnyAsync())
        {
            return Result<PagedResponse<OrganisationMemberResponse>>.NotFound("The organisation does not exist.");
        }

        _logger.LogDebug("Retrieving members for organisation {OrganisationId}.", id);

        IQueryable<ApplicationUserRole> query = _unitOfWork.GetRepository<ApplicationUserRole>()
            .GetQueryable(x => x.OrganisationMembershipId != null && x.OrganisationMembership!.OrganisationId == id);

        if (!string.IsNullOrWhiteSpace(request.SearchTerm))
        {
            string searchTerm = request.SearchTerm.Trim();
            query = query.Where(x => x.User.FirstName.Contains(searchTerm)
                || x.User.LastName.Contains(searchTerm)
                || (x.User.Email != null && x.User.Email.Contains(searchTerm)));
        }

        if (!string.IsNullOrWhiteSpace(request.RoleId))
        {
            query = query.Where(x => x.RoleId == request.RoleId);
        }

        if (request.Active.HasValue)
        {
            query = query.Where(x => x.OrganisationMembership!.Active == request.Active.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.StartDate))
        {
            DateTime startDate = DateTime.ParseExact(request.StartDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            query = query.Where(x => x.OrganisationMembership!.CreatedAt >= startDate);
        }

        if (!string.IsNullOrWhiteSpace(request.EndDate))
        {
            DateTime endDate = DateTime.ParseExact(request.EndDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            query = query.Where(x => x.OrganisationMembership!.CreatedAt <= endDate.Date.AddTicks(TimeSpan.TicksPerDay - 1));
        }

        PagedList<OrganisationMemberResponse> members = await query.ProjectTo<OrganisationMemberResponse>(_mapper.ConfigurationProvider)
            .GetPagedItems(request, x => x.MembershipId, x => x.OrderBy(m => m.LastName).ThenBy(m => m.FirstName));

        PagedResponse<OrganisationMemberResponse> response = new()
        {
            MetaData = members.MetaData,
            Items = members
        };

        _logger.LogDebug("Retrieved {MemberCount} members for organisation {OrganisationId}.", members.Count, id);

        return Result<PagedResponse<OrganisationMemberResponse>>.Success(response);
    }

    public async Task<Result<OrganisationMemberResponse>> GetOrganisationMember(GetOrganisationMemberRequest request)
    {
        if (request is null || !Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationId))
        {
            return Result<OrganisationMemberResponse>.ValidationError("Provide an organisation ID in hyphenated GUID format.");
        }

        if (!Guid.TryParseExact(request.MembershipId, "D", out Guid membershipId))
        {
            return Result<OrganisationMemberResponse>.ValidationError("Provide a membership ID in hyphenated GUID format.");
        }

        if (!await PermissionAccess.IsOrganisationAccessValid(request.OrganisationId, _httpContextAccessor, _unitOfWork))
            return Result<OrganisationMemberResponse>.Forbidden(PermissionAccess.PermissionErrorMessage());

        string id = organisationId.ToString("D");
        string memberId = membershipId.ToString("D");

        OrganisationMemberResponse? member = await _unitOfWork.GetRepository<ApplicationUserRole>()
            .GetQueryable(x => x.OrganisationMembershipId == memberId && x.OrganisationMembership!.OrganisationId == id)
            .ProjectTo<OrganisationMemberResponse>(_mapper.ConfigurationProvider).SingleOrDefaultAsync();

        return member is null
            ? Result<OrganisationMemberResponse>.NotFound("The organisation member does not exist.")
            : Result<OrganisationMemberResponse>.Success(member);
    }

    public async Task<Result<string>> ToggleOrganisationMemberStatus(GetOrganisationMemberRequest request)
    {
        if (request is null || !Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationId))
        {
            return Result<string>.ValidationError("Provide an organisation ID in hyphenated GUID format.");
        }

        if (!Guid.TryParseExact(request.MembershipId, "D", out Guid membershipId))
        {
            return Result<string>.ValidationError("Provide a membership ID in hyphenated GUID format.");
        }

        if (!await PermissionAccess.IsOrganisationAccessValid(request.OrganisationId, _httpContextAccessor, _unitOfWork))
            return Result<string>.Forbidden(PermissionAccess.PermissionErrorMessage());

        try
        {
            return await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

                string id = organisationId.ToString("D");
                string memberId = membershipId.ToString("D");

                OrganisationMembership? membership = await _membershipRepo.GetSingleByAsync(x => x.Id == memberId
                    && x.OrganisationId == id, tracking: true);

                if (membership is null)
                {
                    return Result<string>.NotFound("The organisation member does not exist.");
                }

                if (membership.Active)
                {
                    ApplicationUserRole? userRole = await _unitOfWork.GetRepository<ApplicationUserRole>()
                        .GetSingleByAsync(x => x.OrganisationMembershipId == membership.Id,
                            include: x => x.Include(x => x.Role));

                    // Prevent deactivation of the last active owner.
                    if (userRole?.Role.Code == AppConstants.Roles.OwnerCode)
                    {
                        bool hasOtherOwner = await _unitOfWork.GetRepository<ApplicationUserRole>()
                            .GetQueryable(x => x.OrganisationMembershipId != null
                                && x.OrganisationMembershipId != membership.Id
                                && x.OrganisationMembership!.OrganisationId == id
                                && x.OrganisationMembership.Active
                                && x.User.Active
                                && x.Active && x.Role.Active
                                && x.Role.Code == AppConstants.Roles.OwnerCode
                                && x.Role.RoleType.Active
                                && x.Role.RoleType.Code == AppConstants.RoleTypes.OrganisationCode)
                            .AnyAsync();

                        if (!hasOtherOwner)
                        {
                            return Result<string>.Conflict("The last active owner cannot be deactivated.");
                        }
                    }
                }
                else
                {
                    bool hasActiveMembership = await _membershipRepo.GetQueryable(x => x.UserId == membership.UserId
                        && x.OrganisationId == id && x.Active && x.Id != membership.Id).AnyAsync();

                    if (hasActiveMembership)
                    {
                        return Result<string>.Conflict("The user already has an active membership in this organisation.");
                    }
                }

                membership.Active = !membership.Active;

                if (!membership.Active)
                {
                    membership.IsCurrent = false;
                }

                await _unitOfWork.SaveChangesAsync();
                await transaction.CommitAsync();

                _logger.LogInformation("Toggled organisation membership {MembershipId} to active status {Active}.", membership.Id, membership.Active);

                return Result<string>.Success(membership.Id);
            });
        }
        catch (Exception exception) when (exception is DbUpdateConcurrencyException
            || exception.GetBaseException() is SqlException { Number: 1205 or 2601 or 2627 }
            || exception is AggregateException aggregate && aggregate.Flatten().InnerExceptions.Any(x => x.GetBaseException() is SqlException { Number: 1205 or 2601 or 2627 }))
        {
            return Result<string>.Conflict("A concurrent write conflicted with the organisation membership status toggle.");
        }
    }

    public async Task<Result<string>> LeaveOrganisation(GetOrganisationRequest request)
    {
        if (request is null || !Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationId))
        {
            return Result<string>.ValidationError("Provide an organisation ID in hyphenated GUID format.");
        }

        string? userId = _httpContextAccessor.HttpContext?.User.GetUserId();

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result<string>.Unauthorized("The authenticated user could not be identified.");
        }

        if (!await PermissionAccess.IsOrganisationAccessValid(request.OrganisationId, _httpContextAccessor, _unitOfWork))
            return Result<string>.Forbidden(PermissionAccess.PermissionErrorMessage());

        try
        {
            return await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

                string id = organisationId.ToString("D");

                OrganisationMembership? membership = await _membershipRepo.GetSingleByAsync(x => x.UserId == userId && x.OrganisationId == id && x.Active, tracking: true);
                if (membership is null)
                {
                    return Result<string>.NotFound("The active organisation membership does not exist.");
                }

                ApplicationUserRole? userRole = await _unitOfWork.GetRepository<ApplicationUserRole>().GetSingleByAsync(x => x.OrganisationMembershipId == membership.Id, include: x => x.Include(x => x.Role));
                if (userRole is null)
                {
                    return Result<string>.Conflict("The organisation membership does not have an assigned role.");
                }

                // Prevent the last active owner from leaving the organisation.
                if (userRole.Role.Code == AppConstants.Roles.OwnerCode)
                {
                    bool hasOtherOwner = await _unitOfWork.GetRepository<ApplicationUserRole>()
                        .GetQueryable(x => x.OrganisationMembershipId != null
                            && x.OrganisationMembershipId != membership.Id
                            && x.OrganisationMembership!.OrganisationId == id
                            && x.OrganisationMembership.Active
                            && x.User.Active
                            && x.Active && x.Role.Active
                            && x.Role.Code == AppConstants.Roles.OwnerCode
                            && x.Role.RoleType.Active
                            && x.Role.RoleType.Code == AppConstants.RoleTypes.OrganisationCode)
                        .AnyAsync();

                    if (!hasOtherOwner)
                    {
                        return Result<string>.Conflict("The last active owner cannot leave the organisation.");
                    }
                }

                membership.Active = false;
                membership.IsCurrent = false;

                await _unitOfWork.SaveChangesAsync();
                await transaction.CommitAsync();

                _logger.LogInformation("User {UserId} left organisation {OrganisationId}.", userId, id);

                return Result<string>.Success(id);
            });
        }
        catch (Exception exception) when (exception is DbUpdateConcurrencyException
            || exception.GetBaseException() is SqlException { Number: 1205 }
            || exception is AggregateException aggregate && aggregate.Flatten().InnerExceptions.Any(x => x.GetBaseException() is SqlException { Number: 1205 }))
        {
            return Result<string>.Conflict("A concurrent write conflicted with leaving the organisation.");
        }
    }

    public async Task<Result<OrganisationStatisticsResponse>> GetOrganisationStatistics()
    {
        _logger.LogDebug("Retrieving organisation statistics.");

        DateTime today = DateTime.UtcNow.Date;
        DateTime startOfMonth = new(today.Year, today.Month, 1);
        DateTime startOfYear = new(today.Year, 1, 1);

        OrganisationStatisticsResponse? statistics = await _unitOfWork.GetRepository<Organisation>().GetQueryable()
            .GroupBy(x => 1)
            .Select(x => new OrganisationStatisticsResponse
            {
                TotalOrganisations = x.LongCount(),
                ActiveOrganisations = x.LongCount(o => o.Active),
                InactiveOrganisations = x.LongCount(o => !o.Active),
                OrganisationsRegisteredToday = x.LongCount(o => o.CreatedAt >= today && o.CreatedAt < today.AddDays(1)),
                OrganisationsRegisteredThisMonth = x.LongCount(o => o.CreatedAt >= startOfMonth && o.CreatedAt < startOfMonth.AddMonths(1)),
                OrganisationsRegisteredThisYear = x.LongCount(o => o.CreatedAt >= startOfYear && o.CreatedAt < startOfYear.AddYears(1))
            }).SingleOrDefaultAsync();

        statistics ??= new OrganisationStatisticsResponse();

        OrganisationStatisticsResponse? memberStatistics = await _unitOfWork.GetRepository<ApplicationUserRole>().GetQueryable(x => x.OrganisationMembershipId != null)
            .GroupBy(x => 1)
            .Select(x => new OrganisationStatisticsResponse
            {
                TotalMembers = x.LongCount(),
                ActiveMembers = x.LongCount(m => m.OrganisationMembership!.Active),
                InactiveMembers = x.LongCount(m => !m.OrganisationMembership!.Active),
                TotalOwners = x.LongCount(m => m.Role.Code == AppConstants.Roles.OwnerCode),
                TotalAdmins = x.LongCount(m => m.Role.Code == AppConstants.Roles.AdminCode),
                TotalRegularMembers = x.LongCount(m => m.Role.Code == AppConstants.Roles.MemberCode)
            }).SingleOrDefaultAsync();

        if (memberStatistics is not null)
        {
            statistics.TotalMembers = memberStatistics.TotalMembers;
            statistics.ActiveMembers = memberStatistics.ActiveMembers;
            statistics.InactiveMembers = memberStatistics.InactiveMembers;
            statistics.TotalOwners = memberStatistics.TotalOwners;
            statistics.TotalAdmins = memberStatistics.TotalAdmins;
            statistics.TotalRegularMembers = memberStatistics.TotalRegularMembers;
        }

        _logger.LogDebug("Retrieved organisation statistics successfully.");

        return Result<OrganisationStatisticsResponse>.Success(statistics);
    }

    private static bool IsActiveOwner(ApplicationRole role) =>
        role.Code == AppConstants.Roles.OwnerCode && role.Active
        && role.RoleType is { Active: true, Code: AppConstants.RoleTypes.OrganisationCode };
}
