using AutoMapper;
using AutoMapper.QueryableExtensions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nexora.BackgroundTasks.Interfaces;
using Nexora.Data.Extensions;
using Nexora.Data.Interfaces;
using Nexora.Data.Pagination;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Pagination;
using Nexora.Models.Results;
using Shared.Application.BackgroundTasks;
using Shared.Application.Extensions;
using Shared.Application.Interfaces;
using System.Data;
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace Shared.Application.Services;

public sealed class OrganisationInvitationService : IOrganisationInvitationService
{
    private const int InvitationLifetimeDays = 7;
    private readonly TimeProvider _clock;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IServiceFactory _serviceFactory;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<OrganisationInvitationService> _logger;
    private readonly IRepository<OrganisationInvitation> _invitationRepo;
    private readonly IRepository<InvitationStatus> _invitationStatusRepo;
    private readonly IRepository<Organisation> _organisationRepo;
    private readonly IRepository<OrganisationMembership> _membershipRepo;
    private readonly IRepository<ApplicationUser> _userRepo;
    private readonly IRepository<ApplicationRole> _roleRepo;
    private readonly IRepository<UserType> _userTypeRepo;
    private readonly IRepository<ApplicationUserRole> _userRoleRepo;
    private readonly IMapper _mapper;

    public OrganisationInvitationService(IServiceFactory serviceFactory)
    {
        _clock = serviceFactory.GetService<TimeProvider>();
        _userManager = serviceFactory.GetService<UserManager<ApplicationUser>>();
        _serviceFactory = serviceFactory;
        _unitOfWork = serviceFactory.GetService<IUnitOfWork>();
        _httpContextAccessor = serviceFactory.GetService<IHttpContextAccessor>();
        _logger = serviceFactory.GetService<ILogger<OrganisationInvitationService>>();
        _invitationRepo = _unitOfWork.GetRepository<OrganisationInvitation>();
        _invitationStatusRepo = _unitOfWork.GetRepository<InvitationStatus>();
        _organisationRepo = _unitOfWork.GetRepository<Organisation>();
        _membershipRepo = _unitOfWork.GetRepository<OrganisationMembership>();
        _userRepo = _unitOfWork.GetRepository<ApplicationUser>();
        _roleRepo = _unitOfWork.GetRepository<ApplicationRole>();
        _userRoleRepo = _unitOfWork.GetRepository<ApplicationUserRole>();
        _userTypeRepo = _unitOfWork.GetRepository<UserType>();
        _mapper = serviceFactory.GetService<IMapper>();
    }

    public async Task<Result<ValidateInvitationResponse>> ValidateInvitation(InvitationTokenRequest request)
    {
        if (request is null)
            return Result<ValidateInvitationResponse>.ValidationError("Provide a valid request.");

        if (!Guid.TryParseExact(request.InvitationId, "D", out Guid invitationGuid))
            return Result<ValidateInvitationResponse>.ValidationError("Provide a valid invitation ID.");

        if (string.IsNullOrWhiteSpace(request.Token))
            return Result<ValidateInvitationResponse>.ValidationError("Provide a valid invitation token.");

        string invitationId = invitationGuid.ToString("D");

        _logger.LogInformation("Validating invitation {InvitationId}.", invitationId);

        // Retrieve the invitation and its associated information.
        OrganisationInvitation? invitation = await _invitationRepo.GetQueryable(x => x.Id == invitationId).Include(x => x.Organisation)
            .Include(x => x.Role).ThenInclude(x => x.RoleType).Include(x => x.InvitationStatus).SingleOrDefaultAsync();

        if (invitation is null)
            return Result<ValidateInvitationResponse>.ValidationError("The invitation link is invalid.");
                
        byte[] tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(request.Token));

        if (!CryptographicOperations.FixedTimeEquals(invitation.TokenHash, tokenHash))
            return Result<ValidateInvitationResponse>.ValidationError("The invitation link is invalid.");
                
        if (!invitation.Active)
            return Result<ValidateInvitationResponse>.Conflict("The invitation is inactive.");

        if (!invitation.InvitationStatus.Active)
            return Result<ValidateInvitationResponse>.Conflict("The invitation status is inactive.");

        if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.AcceptedCode)
            return Result<ValidateInvitationResponse>.Conflict("The invitation has already been accepted.");

        if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.DeclinedCode)
            return Result<ValidateInvitationResponse>.Conflict("The invitation has already been declined.");

        if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.RevokedCode)
            return Result<ValidateInvitationResponse>.Conflict("The invitation has been revoked.");

        if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.ExpiredCode)
            return Result<ValidateInvitationResponse>.Conflict("The invitation has expired.");

        if (invitation.InvitationStatus.Code != AppConstants.InvitationStatuses.PendingCode)
            return Result<ValidateInvitationResponse>.Conflict("The invitation is no longer pending.");
                
        DateTimeOffset now = _clock.GetUtcNow();

        if (invitation.ExpiresAt <= now)
            return Result<ValidateInvitationResponse>.Conflict("The invitation has expired.");
                
        if (!invitation.Organisation.Active)
            return Result<ValidateInvitationResponse>.Conflict("The inviting organisation is inactive.");
                
        if (!invitation.Role.Active)
            return Result<ValidateInvitationResponse>.Conflict("The assigned role is inactive.");

        if (!invitation.Role.RoleType.Active)
            return Result<ValidateInvitationResponse>.Conflict("The assigned role type is inactive.");

        if (invitation.Role.RoleType.Code != AppConstants.RoleTypes.OrganisationCode)
            return Result<ValidateInvitationResponse>.Conflict("The assigned role is not an organisation role.");
                
        ApplicationUser? user = await _userRepo.GetSingleByAsync(x => x.NormalizedEmail == invitation.Email);
        if (user is not null)
        {
            if (!user.Active)
                return Result<ValidateInvitationResponse>.Conflict("The user account associated with this invitation is inactive.");

            UserType? userType = await _userTypeRepo.GetSingleByAsync(x => x.Id == user.UserTypeId);

            if (userType is null)
                return Result<ValidateInvitationResponse>.Conflict("The user account does not have a valid user type.");

            if (!userType.Active)
                return Result<ValidateInvitationResponse>.Conflict("The user type associated with this invitation is inactive.");

            if (userType.Code != AppConstants.UserTypes.CustomerCode)
                return Result<ValidateInvitationResponse>.Conflict("Only Customer accounts can accept organisation invitations.");

            // Check whether the user is already an active member of the organisation.
            bool isOrganisationMember = await _membershipRepo.GetQueryable(x => x.OrganisationId == invitation.OrganisationId
                && x.UserId == user.Id && x.Active).AnyAsync();

            if (isOrganisationMember)
                return Result<ValidateInvitationResponse>.Conflict("You are already a member of this organisation.");
        }
                
        ValidateInvitationResponse response = _mapper.Map<ValidateInvitationResponse>(invitation);

        response.UserExists = user is not null;

        _logger.LogInformation("Invitation {InvitationId} validated successfully.", invitationId);

        return Result<ValidateInvitationResponse>.Success(response);
    }

    public async Task<Result<string>> AcceptInvitation(AcceptInvitationRequest request)
    {
        if (request is null)
            return Result<string>.ValidationError("Provide a valid request.");

        if (!Guid.TryParseExact(request.InvitationId, "D", out Guid invitationGuid))
            return Result<string>.ValidationError("Provide a valid invitation ID.");

        if (string.IsNullOrWhiteSpace(request.Token))
            return Result<string>.ValidationError("Provide a valid invitation token.");

        string invitationId = invitationGuid.ToString("D");

        _logger.LogInformation("Accepting invitation {InvitationId}.", invitationId);

        Result<ValidateInvitationResponse> validation = await ValidateInvitation(new InvitationTokenRequest
        {
            InvitationId = invitationId,
            Token = request.Token
        });

        if (!validation.IsSuccess)
            return Result<string>.FromFailure(validation);

        string email = validation.Value!.Email;
        
        ApplicationUser? existingUser = await _userRepo.GetSingleByAsync(x => x.NormalizedEmail == email, tracking: true, include: x => x.Include(x => x.UserType));
                
        ClaimsPrincipal? principal = _httpContextAccessor.HttpContext?.User;

        string? currentUserId = principal?.Identity?.IsAuthenticated == true
            ? principal.FindFirstValue(ClaimTypes.NameIdentifier)
            : null;

        if (principal?.Identity?.IsAuthenticated == true && string.IsNullOrWhiteSpace(currentUserId))
            return Result<string>.Unauthorized("Invalid authenticated user.");

        // Prevent an authenticated user from accepting another user's invitation.
        if (currentUserId is not null && (existingUser is null || existingUser.Id != currentUserId))
            return Result<string>.Forbidden("This invitation belongs to another user account.");

        // Determine the invitation acceptance case.
        bool isNewUser = existingUser is null;
        bool isExistingUnauthenticatedUser = existingUser is not null && currentUserId is null;
        bool isExistingAuthenticatedUser = existingUser is not null && currentUserId is not null;

        string? authenticatedUserId = null;
        string? authenticatedSecurityStamp = null;

        if (existingUser is not null)
        {
            if (!existingUser.Active)
                return Result<string>.Forbidden("The user account is inactive.");

            if (!existingUser.UserType.Active)
                return Result<string>.Forbidden("The user type is inactive.");

            if (existingUser.UserType.Code != AppConstants.UserTypes.CustomerCode)
                return Result<string>.Forbidden("Only Customer accounts can accept organisation invitations.");

            if (!existingUser.EmailConfirmed)
                return Result<string>.Forbidden("Confirm your email address before accepting this invitation.");

            if (await _userManager.IsLockedOutAsync(existingUser))
                return Result<string>.Unauthorized("Invalid credentials.");
        }

        // Case 1: New user accepting an invitation.
        if (isNewUser)
        {
            if (string.IsNullOrWhiteSpace(request.FirstName))
                return Result<string>.ValidationError("Provide your first name.");

            if (string.IsNullOrWhiteSpace(request.LastName))
                return Result<string>.ValidationError("Provide your last name.");

            if (request.FirstName.Trim().Length > 100)
                return Result<string>.ValidationError("First name cannot exceed 100 characters.");

            if (request.LastName.Trim().Length > 100)
                return Result<string>.ValidationError("Last name cannot exceed 100 characters.");

            if (string.IsNullOrWhiteSpace(request.Password))
                return Result<string>.ValidationError("Provide your password.");

            if (string.IsNullOrWhiteSpace(request.ConfirmPassword))
                return Result<string>.ValidationError("Confirm your password.");

            if (request.Password != request.ConfirmPassword)
                return Result<string>.ValidationError("Password and confirmation password do not match.");
        }

        // Case 2: Existing user accepting an invitation without being logged in.
        else if (isExistingUnauthenticatedUser)
        {
            if (string.IsNullOrWhiteSpace(request.Password))
                return Result<string>.ValidationError("Provide your account password.");

            SignInManager<ApplicationUser> signInManager =  _serviceFactory.GetService<SignInManager<ApplicationUser>>();

            IAuditTrailService audits = _serviceFactory.GetService<IAuditTrailService>();
                        
            SignInResult signIn = await signInManager.CheckPasswordSignInAsync(existingUser!, request.Password, lockoutOnFailure: true);
            if (signIn.IsLockedOut)
            {
                await audits.RecordAuthenticationEvent("AccountLocked", AppConstants.AuditOutcomes.DeniedCode, "Invitation authentication triggered account lockout.", existingUser);

                return Result<string>.Unauthorized("Invalid credentials.");
            }

            if (!signIn.Succeeded)
            {
                await audits.RecordAuthenticationEvent("LoginFailed", AppConstants.AuditOutcomes.FailedCode, "Invitation authentication failed.", existingUser);

                return Result<string>.Unauthorized("Invalid credentials.");
            }

            // Prevent password verification from bypassing two-factor authentication.
            if (await _userManager.GetTwoFactorEnabledAsync(existingUser!))
                return Result<string>.Unauthorized("Complete two-factor authentication before accepting this invitation.");

            authenticatedUserId = existingUser!.Id;
            authenticatedSecurityStamp = existingUser.SecurityStamp;
        }

        // Case 3: Existing user accepting an invitation while logged in.
        else if (isExistingAuthenticatedUser)
        {
            if (existingUser!.Id != currentUserId)
                return Result<string>.Forbidden("This invitation belongs to another user account.");

            authenticatedUserId = existingUser.Id;
            authenticatedSecurityStamp = existingUser.SecurityStamp;
        }

        try
        {
            return await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
                                
                OrganisationInvitation? invitation = await _invitationRepo.GetSingleByAsync(x => x.Id == invitationId, tracking: true,
                    include: x => x.Include(x => x.Organisation).Include(x => x.Role).ThenInclude(x => x.RoleType).Include(x => x.InvitationStatus));

                if (invitation is null)
                    return Result<string>.ValidationError("The invitation link is invalid.");
                                
                byte[] tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(request.Token));

                if (!CryptographicOperations.FixedTimeEquals(invitation.TokenHash, tokenHash))
                    return Result<string>.ValidationError("The invitation link is invalid.");

                if (invitation.Email != email)
                    return Result<string>.Conflict("The invitation has changed. Open the invitation link again.");
                                
                if (!invitation.Active)
                    return Result<string>.Conflict("The invitation is inactive.");

                if (!invitation.InvitationStatus.Active)
                    return Result<string>.Conflict("The invitation status is inactive.");

                if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.AcceptedCode)
                    return Result<string>.Conflict("The invitation has already been accepted.");

                if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.DeclinedCode)
                    return Result<string>.Conflict("The invitation has already been declined.");

                if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.RevokedCode)
                    return Result<string>.Conflict("The invitation has been revoked.");

                if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.ExpiredCode)
                    return Result<string>.Conflict("The invitation has expired.");

                if (invitation.InvitationStatus.Code != AppConstants.InvitationStatuses.PendingCode)
                    return Result<string>.Conflict("The invitation is no longer pending.");
                                
                DateTimeOffset now = _clock.GetUtcNow();

                if (invitation.ExpiresAt <= now)
                    return Result<string>.Conflict("The invitation has expired.");
                                
                if (!invitation.Organisation.Active)
                    return Result<string>.Conflict("The inviting organisation is inactive.");
                                
                if (!invitation.Role.Active)
                    return Result<string>.Conflict("The assigned role is inactive.");

                if (!invitation.Role.RoleType.Active)
                    return Result<string>.Conflict("The assigned role type is inactive.");

                if (invitation.Role.RoleType.Code != AppConstants.RoleTypes.OrganisationCode)
                    return Result<string>.Conflict("The assigned role is not an organisation role.");

                if (invitation.Role.Code == AppConstants.Roles.OwnerCode)
                    return Result<string>.Forbidden("The Owner role cannot be assigned through an invitation.");
                                
                InvitationStatus? acceptedStatus = await _invitationStatusRepo.GetSingleByAsync(x => x.Code == AppConstants.InvitationStatuses.AcceptedCode && x.Active);
                if (acceptedStatus is null)
                    return Result<string>.Conflict("An active accepted invitation status is required.");

                // Retrieve the current account associated with the invitation.
                ApplicationUser? user = await _userRepo.GetSingleByAsync(x => x.NormalizedEmail == invitation.Email, tracking: false,
                    include: x => x.Include(x => x.UserType));

                // Create the new Customer account.
                if (isNewUser)
                {
                    if (user is not null)
                        return Result<string>.Conflict("An account already exists with the invitation email address.");
                                        
                    UserType? customerType = await _userTypeRepo.GetSingleByAsync(x => x.Code == AppConstants.UserTypes.CustomerCode && x.Active);
                    if (customerType is null)
                        return Result<string>.Conflict("An active Customer user type is required.");
                                        
                    user = new ApplicationUser
                    {
                        FirstName = request.FirstName!.Trim(),
                        LastName = request.LastName!.Trim(),
                        Email = invitation.Email,
                        UserName = invitation.Email,
                        UserTypeId = customerType.Id,
                        EmailConfirmed = true,
                        Active = true,
                        LockoutEnabled = true
                    };
                                        
                    user.Customer = new Customer
                    {
                        UserId = user.Id,
                        User = user
                    };
                                        
                    OrganisationMembership membership = new()
                    {
                        OrganisationId = invitation.OrganisationId,
                        UserId = user.Id,
                        Active = true,
                        IsCurrent = true
                    };

                    user.OrganisationMemberships.Add(membership);
                                        
                    user.UserRoles.Add(new ApplicationUserRole
                    {
                        UserId = user.Id,
                        RoleId = invitation.RoleId,
                        OrganisationMembershipId = membership.Id,
                        OrganisationMembership = membership,
                        Active = true
                    });
                                       
                    IdentityResult creation = await _userManager.CreateAsync(user, request.Password!);

                    if (!creation.Succeeded)
                    {
                        _logger.LogWarning("Identity rejected invitation account creation with codes {IdentityErrorCodes}.",
                            string.Join(", ", creation.Errors.Select(x => x.Code)));

                        if (creation.Errors.Any(x => x.Code == "DuplicateEmail" || x.Code == "DuplicateUserName"))
                            return Result<string>.Conflict("An account already exists with the invitation email address.");

                        return Result<string>.ValidationError(
                            string.Join("\n", creation.Errors.Select(x => x.Description)));
                    }
                }

                // Create the organisation membership for an existing Customer.
                else
                {
                    if (user is null)
                        return Result<string>.Conflict("The user account no longer exists.");
                                        
                    if (user.Id != authenticatedUserId)
                        return Result<string>.Unauthorized("Authenticate your account before accepting this invitation.");

                    if (user.SecurityStamp != authenticatedSecurityStamp)
                        return Result<string>.Unauthorized("Your account credentials have changed. Authenticate again.");
                                        
                    if (!user.Active)
                        return Result<string>.Forbidden("The user account is inactive.");

                    if (!user.UserType.Active)
                        return Result<string>.Forbidden("The user type is inactive.");

                    if (user.UserType.Code != AppConstants.UserTypes.CustomerCode)
                        return Result<string>.Forbidden("Only Customer accounts can accept organisation invitations.");

                    if (!user.EmailConfirmed)
                        return Result<string>.Forbidden("Confirm your email address before accepting this invitation.");

                    if (await _userManager.IsLockedOutAsync(user))
                        return Result<string>.Unauthorized("Invalid credentials.");

                    if (isExistingUnauthenticatedUser && await _userManager.GetTwoFactorEnabledAsync(user))
                        return Result<string>.Unauthorized("Complete two-factor authentication before accepting this invitation.");

                    bool isOrganisationMember = await _membershipRepo.GetQueryable(x => x.OrganisationId == invitation.OrganisationId
                        && x.UserId == user.Id && x.Active).AnyAsync();

                    if (isOrganisationMember)
                        return Result<string>.Conflict("You are already a member of this organisation.");

                    // Check whether the user has a current organisation.
                    bool hasCurrentOrganisation = await _membershipRepo.GetQueryable(x => x.UserId == user.Id && x.IsCurrent).AnyAsync();

                    // Create the organisation membership.
                    OrganisationMembership membership = new()
                    {
                        OrganisationId = invitation.OrganisationId,
                        UserId = user.Id,
                        Active = true,
                        IsCurrent = !hasCurrentOrganisation
                    };

                    await _membershipRepo.AddAsync(membership);

                    // Assign the organisation role.
                    ApplicationUserRole userRole = new()
                    {
                        UserId = user.Id,
                        RoleId = invitation.RoleId,
                        OrganisationMembershipId = membership.Id,
                        Active = true
                    };

                    await _userRoleRepo.AddAsync(userRole);
                }

                DateTimeOffset acceptedAt = _clock.GetUtcNow();
                if (invitation.ExpiresAt <= acceptedAt)
                    return Result<string>.Conflict("The invitation has expired.");

                // Update the invitation status.
                invitation.InvitationStatusId = acceptedStatus.Id;
                invitation.AcceptedAt = acceptedAt;

                await _unitOfWork.SaveChangesAsync();

                await transaction.CommitAsync();

                _logger.LogInformation("Invitation {InvitationId} accepted successfully by user {UserId}.", invitationId, user.Id);

                return Result<string>.Success(invitation.OrganisationId);
            });
        }
        catch (DbUpdateConcurrencyException exception)
        {
            _logger.LogWarning(exception, "A concurrency conflict occurred while accepting invitation {InvitationId}.",
                invitationId);

            return Result<string>.Conflict("The invitation or account information has changed. Try again.");
        }
        catch (Exception exception) when (exception.ContainsSqlServerError(1205)
            || exception.ContainsSqlServerError(2601)
            || exception.ContainsSqlServerError(2627))
        {
            _logger.LogWarning(exception, "A database conflict occurred while accepting invitation {InvitationId}.",
                invitationId);

            return Result<string>.Conflict("The invitation could not be accepted due to a concurrent operation. Try again.");
        }
    }

    public async Task<Result<string>> CreateInvitation(CreateInvitationRequest request)
    {
        if (request is null
            || !Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationGuid)
            || !Guid.TryParseExact(request.RoleId, "D", out Guid roleGuid)
            || string.IsNullOrWhiteSpace(request.Email))
        {
            return Result<string>.ValidationError("Provide a valid organisation, role and email address.");
        }

        string organisationId = organisationGuid.ToString("D");
        string roleId = roleGuid.ToString("D");
        string email = request.Email.Trim();
        string normalizedEmail = _userManager.NormalizeEmail(email)!;

        _logger.LogInformation("Creating invitation for organisation {OrganisationId}.", organisationId);

        OrganisationInvitationEmailRequest? emailRequest = null;

        try
        {
            Result<string> result = await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                emailRequest = null;

                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
                                
                if (!await PermissionAccess.IsOrganisationAccessValid(organisationId, _httpContextAccessor, _unitOfWork))
                    return Result<string>.Forbidden(PermissionAccess.PermissionErrorMessage());

                Organisation? organisation = await _organisationRepo.GetSingleByAsync(x => x.Id == organisationId);
                if (organisation is null)
                    return Result<string>.NotFound("The organisation does not exist.");

                if (!organisation.Active)
                    return Result<string>.Conflict("The organisation is inactive.");

                ApplicationRole? role = await _roleRepo.GetQueryable(x => x.Id == roleId).Include(x => x.RoleType).SingleOrDefaultAsync();
                if (role is null)
                    return Result<string>.NotFound("The selected role does not exist.");

                if (!role.Active)
                    return Result<string>.ValidationError("The selected role is inactive.");

                if (!role.RoleType.Active)
                    return Result<string>.ValidationError("The selected role belongs to an inactive role type.");

                if (role.RoleType.Code != AppConstants.RoleTypes.OrganisationCode)
                    return Result<string>.ValidationError("The selected role is not an organisation role.");

                if (role.Code == AppConstants.Roles.OwnerCode)
                    return Result<string>.Forbidden("The Owner role cannot be assigned through an invitation.");

                ApplicationUser? user = await _userRepo.GetQueryable(x => x.NormalizedEmail == normalizedEmail).Include(x => x.UserType).SingleOrDefaultAsync();
                if (user is not null)
                {
                    if (user.UserType.Code != AppConstants.UserTypes.CustomerCode)
                        return Result<string>.ValidationError("Only Customer accounts can join an organisation.");

                    if (!user.Active || !user.UserType.Active)
                        return Result<string>.Conflict("The recipient's account is inactive.");
                                        
                    bool isMember = await _membershipRepo.GetQueryable(x => x.OrganisationId == organisationId && x.UserId == user.Id && x.Active).AnyAsync();
                    if (isMember)
                        return Result<string>.Conflict("The recipient is already a member of this organisation.");
                }

                InvitationStatus? pendingStatus = await _invitationStatusRepo.GetSingleByAsync(x => x.Code == AppConstants.InvitationStatuses.PendingCode && x.Active);
                if (pendingStatus is null)
                    return Result<string>.Conflict("An active Pending invitation status is required.");

                DateTimeOffset now = _clock.GetUtcNow();
                                
                List<OrganisationInvitation> pendingInvitations = await _invitationRepo.GetQueryable(x => x.OrganisationId == organisationId
                    && x.Email == normalizedEmail && x.Active && x.InvitationStatusId == pendingStatus.Id, tracking: true).ToListAsync();
                                
                if (pendingInvitations.Any(x => x.ExpiresAt > now))
                    return Result<string>.Conflict("An outstanding invitation already exists for this recipient.");

                // Update expired Pending invitations.
                if (pendingInvitations.Count > 0)
                {
                    InvitationStatus? expiredStatus = await _invitationStatusRepo.GetSingleByAsync(x => x.Code == AppConstants.InvitationStatuses.ExpiredCode && x.Active);
                    if (expiredStatus is null)
                        return Result<string>.Conflict("An active Expired invitation status is required.");

                    foreach (OrganisationInvitation pendingInvitation in pendingInvitations)
                    {
                        pendingInvitation.InvitationStatusId = expiredStatus.Id;
                    }
                }
                                
                string token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(64));
                byte[] tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(token));

                OrganisationInvitation invitation = new()
                {
                    OrganisationId = organisationId,
                    Email = normalizedEmail,
                    RoleId = roleId,
                    InvitationStatusId = pendingStatus.Id,
                    TokenHash = tokenHash,
                    ExpiresAt = now.AddDays(InvitationLifetimeDays)
                };

                await _invitationRepo.AddAsync(invitation);

                emailRequest = new OrganisationInvitationEmailRequest
                {
                    InvitationId = invitation.Id,
                    Email = email,
                    OrganisationName = organisation.Name,
                    RoleName = role.Name!,
                    Token = token,
                    ExpiresAt = invitation.ExpiresAt
                };

                await transaction.CommitAsync();

                return Result<string>.Created(invitation.Id);
            });

            if (!result.IsSuccess)
            {
                return result;
            }

            if (emailRequest is not null)
            {
                try
                {
                    _serviceFactory.GetService<IBackgroundTaskQueue>().Enqueue<SendOrganisationInvitationEmailTask, OrganisationInvitationEmailRequest>(emailRequest);
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception, "Invitation email could not be queued for invitation {InvitationId}.", emailRequest.InvitationId);
                }
            }

            _logger.LogInformation("Invitation {InvitationId} created successfully for organisation {OrganisationId}.",
                result.Value, organisationId);

            return result;
        }
        catch (DbUpdateConcurrencyException exception)
        {
            _logger.LogWarning(exception, "Concurrent invitation creation detected for organisation {OrganisationId}.", organisationId);

            return Result<string>.Conflict("The invitation could not be created due to a concurrent operation.");
        }
        catch (Exception exception) when (exception.ContainsSqlServerError(1205) || exception.ContainsSqlServerError(2601)
            || exception.ContainsSqlServerError(2627))
        {
            _logger.LogWarning(exception, "Invitation creation conflict for organisation {OrganisationId}.", organisationId);

            return Result<string>.Conflict("The invitation could not be created due to a concurrent operation.");
        }
    }

    public async Task<Result<int>> CreateInvitations(CreateInvitationsRequest request)
    {
        if (request is null
            || !Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationGuid)
            || request.Invitations is null || request.Invitations.Count == 0)
        {
            return Result<int>.ValidationError("Provide a valid organisation and at least one invitation.");
        }

        if (request.Invitations.Any(x => x is null))
            return Result<int>.ValidationError("Invitation entries cannot be null.");

        if (request.Invitations.Any(x => string.IsNullOrWhiteSpace(x.Email)))
        {
            List<int> invalidPositions = request.Invitations
                .Select((invitation, index) => new { invitation.Email, Position = index + 1 })
                .Where(x => string.IsNullOrWhiteSpace(x.Email))
                .Select(x => x.Position).ToList();

            return Result<int>.ValidationError($"Email addresses are required for invitation entries: {string.Join(", ", invalidPositions)}.");
        }

        List<string> invalidRoleEmails = request.Invitations.Where(x => !Guid.TryParseExact(x.RoleId, "D", out _))
            .Select(x => x.Email.Trim()).Distinct().ToList();

        if (invalidRoleEmails.Count > 0)
            return Result<int>.ValidationError($"Valid role IDs are required for: {string.Join(", ", invalidRoleEmails)}.");

        string organisationId = organisationGuid.ToString("D");

        List<InvitationRequest> invitationRequests = request.Invitations.Select(x => new InvitationRequest
        {
            Email = x.Email.Trim(),
            RoleId = Guid.Parse(x.RoleId).ToString("D")
        }).ToList();

        List<string> normalizedEmails = invitationRequests.Select(x => _userManager.NormalizeEmail(x.Email)!).ToList();

        List<string> duplicateEmails = invitationRequests
            .GroupBy(x => _userManager.NormalizeEmail(x.Email))
            .Where(x => x.Count() > 1)
            .Select(x => x.First().Email).ToList();

        if (duplicateEmails.Count > 0)
            return Result<int>.ValidationError($"Duplicate email addresses are not permitted: {string.Join(", ", duplicateEmails)}.");

        List<string> roleIds = invitationRequests.Select(x => x.RoleId).Distinct().ToList();

        _logger.LogInformation("Creating {InvitationCount} invitations for organisation {OrganisationId}.",
            invitationRequests.Count, organisationId);

        List<OrganisationInvitationEmailRequest> emailRequests = [];

        try
        {
            Result<int> result = await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                emailRequests.Clear();

                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
                                
                if (!await PermissionAccess.IsOrganisationAccessValid(organisationId, _httpContextAccessor, _unitOfWork))
                    return Result<int>.Forbidden(PermissionAccess.PermissionErrorMessage());

                Organisation? organisation = await _organisationRepo.GetSingleByAsync(x => x.Id == organisationId);
                if (organisation is null)
                    return Result<int>.NotFound("The organisation does not exist.");

                if (!organisation.Active)
                    return Result<int>.Conflict("The organisation is inactive.");
                                
                List<ApplicationRole> roles = await _roleRepo.GetQueryable(x => roleIds.Contains(x.Id))
                    .Include(x => x.RoleType).ToListAsync();

                List<string> missingRoleEmails = invitationRequests
                    .Where(x => !roles.Any(role => role.Id == x.RoleId))
                    .Select(x => x.Email).ToList();

                if (missingRoleEmails.Count > 0)
                    return Result<int>.NotFound($"The selected roles do not exist for: {string.Join(", ", missingRoleEmails)}.");
                                
                List<string> inactiveRoleIds = roles.Where(x => !x.Active)
                    .Select(x => x.Id).ToList();

                List<string> inactiveRoleEmails = invitationRequests.Where(x => inactiveRoleIds.Contains(x.RoleId))
                    .Select(x => x.Email).ToList();

                if (inactiveRoleEmails.Count > 0)
                    return Result<int>.ValidationError($"The selected roles are inactive for: {string.Join(", ", inactiveRoleEmails)}.");
                                
                List<string> inactiveRoleTypeRoleIds = roles.Where(x => !x.RoleType.Active)
                    .Select(x => x.Id).ToList();

                List<string> inactiveRoleTypeEmails = invitationRequests.Where(x => inactiveRoleTypeRoleIds.Contains(x.RoleId))
                    .Select(x => x.Email).ToList();

                if (inactiveRoleTypeEmails.Count > 0)
                    return Result<int>.ValidationError($"The selected roles belong to inactive role types for: {string.Join(", ", inactiveRoleTypeEmails)}.");
                                
                List<string> invalidOrganisationRoleIds = roles.Where(x => x.RoleType.Code != AppConstants.RoleTypes.OrganisationCode)
                    .Select(x => x.Id).ToList();

                List<string> invalidOrganisationRoleEmails = invitationRequests.Where(x => invalidOrganisationRoleIds.Contains(x.RoleId))
                    .Select(x => x.Email).ToList();

                if (invalidOrganisationRoleEmails.Count > 0)
                    return Result<int>.ValidationError($"The selected roles are not organisation roles for: {string.Join(", ", invalidOrganisationRoleEmails)}.");

                List<string> ownerRoleIds = roles.Where(x => x.Code == AppConstants.Roles.OwnerCode)
                    .Select(x => x.Id).ToList();

                List<string> ownerRoleEmails = invitationRequests.Where(x => ownerRoleIds.Contains(x.RoleId))
                    .Select(x => x.Email).ToList();

                if (ownerRoleEmails.Count > 0)
                    return Result<int>.Forbidden($"The Owner role cannot be assigned through an invitation to: {string.Join(", ", ownerRoleEmails)}.");

                // Retrieve existing user accounts.
                List<ApplicationUser> users = await _userRepo.GetQueryable(x => x.NormalizedEmail != null && normalizedEmails.Contains(x.NormalizedEmail))
                    .Include(x => x.UserType).ToListAsync();

                List<string> nonCustomerEmails = users.Where(x => x.UserType.Code != AppConstants.UserTypes.CustomerCode)
                    .Select(x => x.NormalizedEmail!).ToList();

                List<string> invalidAccountEmails = invitationRequests
                    .Where(x => nonCustomerEmails.Contains(_userManager.NormalizeEmail(x.Email)!))
                    .Select(x => x.Email).ToList();

                if (invalidAccountEmails.Count > 0)
                    return Result<int>.ValidationError($"Only Customer accounts can join an organisation. Invalid accounts: {string.Join(", ", invalidAccountEmails)}.");

                List<string> inactiveUserEmails = users.Where(x => !x.Active || !x.UserType.Active)
                    .Select(x => x.NormalizedEmail!).ToList();

                List<string> inactiveAccountEmails = invitationRequests
                    .Where(x => inactiveUserEmails.Contains(_userManager.NormalizeEmail(x.Email)!))
                    .Select(x => x.Email).ToList();

                if (inactiveAccountEmails.Count > 0)
                    return Result<int>.Conflict($"The following recipient accounts are inactive: {string.Join(", ", inactiveAccountEmails)}.");

                // Check whether any recipient is already an active member.
                List<string> userIds = users.Select(x => x.Id).ToList();

                if (userIds.Count > 0)
                {
                    List<string> existingMemberUserIds = await _membershipRepo.GetQueryable(x => x.OrganisationId == organisationId
                        && userIds.Contains(x.UserId) && x.Active)
                        .Select(x => x.UserId).Distinct().ToListAsync();

                    List<string> existingMemberNormalizedEmails = users
                        .Where(x => existingMemberUserIds.Contains(x.Id))
                        .Select(x => x.NormalizedEmail!).ToList();

                    List<string> existingMemberEmails = invitationRequests
                        .Where(x => existingMemberNormalizedEmails.Contains(_userManager.NormalizeEmail(x.Email)!))
                        .Select(x => x.Email).ToList();

                    if (existingMemberEmails.Count > 0)
                        return Result<int>.Conflict($"The following recipients are already members of this organisation: {string.Join(", ", existingMemberEmails)}.");
                }

                InvitationStatus? pendingStatus = await _invitationStatusRepo.GetSingleByAsync(x => x.Code == AppConstants.InvitationStatuses.PendingCode && x.Active);

                if (pendingStatus is null)
                    return Result<int>.Conflict("An active Pending invitation status is required.");

                DateTimeOffset now = _clock.GetUtcNow();
                                
                List<OrganisationInvitation> pendingInvitations = await _invitationRepo.GetQueryable(x => x.OrganisationId == organisationId
                    && normalizedEmails.Contains(x.Email) && x.Active
                    && x.InvitationStatusId == pendingStatus.Id, tracking: true).ToListAsync();

                // Check for outstanding invitations.
                List<string> outstandingInvitationEmails = pendingInvitations
                    .Where(x => x.ExpiresAt > now)
                    .Select(x => x.Email).Distinct().ToList();

                List<string> outstandingRecipientEmails = invitationRequests
                    .Where(x => outstandingInvitationEmails.Contains(_userManager.NormalizeEmail(x.Email)!))
                    .Select(x => x.Email).ToList();

                if (outstandingRecipientEmails.Count > 0)
                    return Result<int>.Conflict($"The following recipients already have outstanding invitations: {string.Join(", ", outstandingRecipientEmails)}.");

                // Update expired Pending invitations.
                if (pendingInvitations.Count > 0)
                {
                    InvitationStatus? expiredStatus = await _invitationStatusRepo.GetSingleByAsync(x => x.Code == AppConstants.InvitationStatuses.ExpiredCode && x.Active);

                    if (expiredStatus is null)
                        return Result<int>.Conflict("An active Expired invitation status is required.");

                    foreach (OrganisationInvitation pendingInvitation in pendingInvitations)
                    {
                        pendingInvitation.InvitationStatusId = expiredStatus.Id;
                    }
                }

                List<OrganisationInvitation> invitations = [];

                foreach (InvitationRequest invitationRequest in invitationRequests)
                {
                    ApplicationRole role = roles.Single(x => x.Id == invitationRequest.RoleId);
                                        
                    string token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(64));
                    byte[] tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(token));

                    OrganisationInvitation invitation = new()
                    {
                        OrganisationId = organisationId,
                        Email = _userManager.NormalizeEmail(invitationRequest.Email)!,
                        RoleId = role.Id,
                        InvitationStatusId = pendingStatus.Id,
                        TokenHash = tokenHash,
                        ExpiresAt = now.AddDays(InvitationLifetimeDays)
                    };

                    invitations.Add(invitation);

                    emailRequests.Add(new OrganisationInvitationEmailRequest
                    {
                        InvitationId = invitation.Id,
                        Email = invitationRequest.Email,
                        OrganisationName = organisation.Name,
                        RoleName = role.Name!,
                        Token = token,
                        ExpiresAt = invitation.ExpiresAt
                    });
                }

                await _invitationRepo.AddRangeAsync(invitations);

                await transaction.CommitAsync();

                return Result<int>.Created(invitations.Count);
            });

            if (!result.IsSuccess)
            {
                return result;
            }

            // Queue invitation emails after the transaction has committed.
            foreach (OrganisationInvitationEmailRequest emailRequest in emailRequests)
            {
                try
                {
                    _serviceFactory.GetService<IBackgroundTaskQueue>().Enqueue<SendOrganisationInvitationEmailTask, OrganisationInvitationEmailRequest>(emailRequest);
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception, "Invitation email could not be queued for invitation {InvitationId}.", emailRequest.InvitationId);
                }
            }

            _logger.LogInformation("{InvitationCount} invitations created successfully for organisation {OrganisationId}.", result.Value, organisationId);

            return result;
        }
        catch (DbUpdateConcurrencyException exception)
        {
            _logger.LogWarning(exception, "Concurrent invitation creation detected for organisation {OrganisationId}.", organisationId);

            return Result<int>.Conflict("The invitations could not be created due to a concurrent operation.");
        }
        catch (Exception exception) when (exception.ContainsSqlServerError(1205) || exception.ContainsSqlServerError(2601)
            || exception.ContainsSqlServerError(2627))
        {
            _logger.LogWarning(exception, "Invitation creation conflict for organisation {OrganisationId}.", organisationId);

            return Result<int>.Conflict("The invitations could not be created due to a concurrent operation.");
        }
    }

    public async Task<Result<OrganisationInvitationResponse>> GetInvitation(GetInvitationRequest request)
    {
        if (request is null || !Guid.TryParseExact(request.InvitationId, "D", out Guid invitationGuid))
            return Result<OrganisationInvitationResponse>.ValidationError("Provide a valid invitation ID.");

        string invitationId = invitationGuid.ToString("D");

        _logger.LogInformation("Retrieving invitation {InvitationId}.", invitationId);
                
        OrganisationInvitation? invitation = await _invitationRepo.GetQueryable(x => x.Id == invitationId).Include(x => x.Organisation)
            .Include(x => x.Role).Include(x => x.InvitationStatus).SingleOrDefaultAsync();

        if (invitation is null)
            return Result<OrganisationInvitationResponse>.NotFound("The invitation does not exist.");
                
        if (!await PermissionAccess.IsOrganisationAccessValid(invitation.OrganisationId, _httpContextAccessor, _unitOfWork))
            return Result<OrganisationInvitationResponse>.Forbidden(PermissionAccess.PermissionErrorMessage());

        OrganisationInvitationResponse response = _mapper.Map<OrganisationInvitationResponse>(invitation);

        // Determine whether the Pending invitation has expired.
        DateTimeOffset now = _clock.GetUtcNow();

        if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.PendingCode
            && invitation.ExpiresAt <= now)
        {
            InvitationStatus? expiredStatus = await _invitationStatusRepo.GetSingleByAsync(x => x.Code == AppConstants.InvitationStatuses.ExpiredCode && x.Active);
            if (expiredStatus is null)
                return Result<OrganisationInvitationResponse>.Conflict("An active Expired invitation status is required.");

            response.InvitationStatusId = expiredStatus.Id;
            response.InvitationStatus = expiredStatus.Name;
        }

        _logger.LogInformation("Invitation {InvitationId} retrieved successfully.", invitationId);

        return Result<OrganisationInvitationResponse>.Success(response);
    }

    public async Task<Result<PagedResponse<OrganisationInvitationResponse>>> GetInvitations(GetInvitationsRequest request)
    {
        if (request is null || !Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationGuid))
            return Result<PagedResponse<OrganisationInvitationResponse>>.ValidationError("Provide a valid organisation ID.");

        string organisationId = organisationGuid.ToString("D");

        string? roleId = null;

        if (request.RoleId is not null)
        {
            if (!Guid.TryParseExact(request.RoleId, "D", out Guid roleGuid))
                return Result<PagedResponse<OrganisationInvitationResponse>>.ValidationError("Provide a valid role ID.");

            roleId = roleGuid.ToString("D");
        }

        if (request.InvitationStatusId.HasValue && request.InvitationStatusId.Value <= 0)
            return Result<PagedResponse<OrganisationInvitationResponse>>.ValidationError("Provide a valid invitation status ID.");

        DateTime? startDate = null;
        DateTime? endDate = null;

        if (!string.IsNullOrWhiteSpace(request.StartDate))
        {
            if (!DateTime.TryParseExact(request.StartDate, "dd-MM-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsedStartDate))
            {
                return Result<PagedResponse<OrganisationInvitationResponse>>.ValidationError("Start date must be in dd-MM-yyyy format.");
            }

            startDate = parsedStartDate.Date;
        }

        if (!string.IsNullOrWhiteSpace(request.EndDate))
        {
            if (!DateTime.TryParseExact(request.EndDate, "dd-MM-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsedEndDate))
            {
                return Result<PagedResponse<OrganisationInvitationResponse>>.ValidationError("End date must be in dd-MM-yyyy format.");
            }

            endDate = parsedEndDate.Date;
        }

        if (startDate.HasValue && endDate.HasValue && startDate.Value > endDate.Value)
            return Result<PagedResponse<OrganisationInvitationResponse>>.ValidationError("Start date cannot be greater than end date.");

        _logger.LogInformation("Retrieving invitations for organisation {OrganisationId}.", organisationId);
                
        if (!await PermissionAccess.IsOrganisationAccessValid(organisationId, _httpContextAccessor, _unitOfWork))
            return Result<PagedResponse<OrganisationInvitationResponse>>.Forbidden(PermissionAccess.PermissionErrorMessage());

        Organisation? organisation = await _organisationRepo.GetSingleByAsync(x => x.Id == organisationId);
        if (organisation is null)
            return Result<PagedResponse<OrganisationInvitationResponse>>.NotFound("The organisation does not exist.");
                
        // Retrieve all active invitation statuses.
        List<InvitationStatus> invitationStatuses = await _invitationStatusRepo.GetQueryable(x => x.Active).ToListAsync();

        InvitationStatus? pendingStatus = invitationStatuses.SingleOrDefault(x => x.Code == AppConstants.InvitationStatuses.PendingCode);
        if (pendingStatus is null)
            return Result<PagedResponse<OrganisationInvitationResponse>>.Conflict("An active Pending invitation status is required.");

        InvitationStatus? expiredStatus = invitationStatuses.SingleOrDefault(x => x.Code == AppConstants.InvitationStatuses.ExpiredCode);
        if (expiredStatus is null)
            return Result<PagedResponse<OrganisationInvitationResponse>>.Conflict("An active Expired invitation status is required.");

        DateTimeOffset now = _clock.GetUtcNow();

        IQueryable<OrganisationInvitation> query = _invitationRepo.GetQueryable(x => x.OrganisationId == organisationId);
                
        if (roleId is not null)
            query = query.Where(x => x.RoleId == roleId);
                
        if (request.InvitationStatusId.HasValue)
        {
            InvitationStatus? invitationStatus = invitationStatuses.SingleOrDefault(x => x.Id == request.InvitationStatusId.Value);

            if (invitationStatus is null)
                return Result<PagedResponse<OrganisationInvitationResponse>>.ValidationError("The selected invitation status does not exist or is inactive.");

            if (invitationStatus.Code == AppConstants.InvitationStatuses.PendingCode)
            {
                query = query.Where(x => x.InvitationStatusId == pendingStatus.Id && x.ExpiresAt > now);
            }
            else if (invitationStatus.Code == AppConstants.InvitationStatuses.ExpiredCode)
            {
                query = query.Where(x => x.InvitationStatusId == expiredStatus.Id || (x.InvitationStatusId == pendingStatus.Id && x.ExpiresAt <= now));
            }
            else
            {
                query = query.Where(x => x.InvitationStatusId == invitationStatus.Id);
            }
        }
               
        if (request.Active.HasValue)
            query = query.Where(x => x.Active == request.Active.Value);
                
        if (startDate.HasValue)
            query = query.Where(x => x.CreatedAt >= startDate.Value);

        if (endDate.HasValue)
        {
            if (endDate.Value == DateTime.MaxValue.Date)
            {
                query = query.Where(x => x.CreatedAt <= DateTime.MaxValue);
            }
            else
            {
                DateTime exclusiveEndDate = endDate.Value.AddDays(1);

                query = query.Where(x => x.CreatedAt < exclusiveEndDate);
            }
        }
                
        if (!string.IsNullOrWhiteSpace(request.SearchTerm))
        {
            string searchTerm = request.SearchTerm.Trim();

            query = query.Where(x => x.Email.Contains(searchTerm) || (x.Role.Name != null && x.Role.Name.Contains(searchTerm)));
        }
                
        IQueryable<OrganisationInvitationResponse> invitationQuery = query.ProjectTo<OrganisationInvitationResponse>(_mapper.ConfigurationProvider);

        PagedList<OrganisationInvitationResponse> invitations = await invitationQuery.GetPagedItems(request, x => x.InvitationId, x => x.OrderByDescending(invitation => invitation.CreatedAt));

        // Update the effective status of expired Pending invitations.
        foreach (OrganisationInvitationResponse invitation in invitations)
        {
            if (invitation.InvitationStatusId == pendingStatus.Id && invitation.ExpiresAt <= now)
            {
                invitation.InvitationStatusId = expiredStatus.Id;
                invitation.InvitationStatus = expiredStatus.Name;
            }
        }

        PagedResponse<OrganisationInvitationResponse> response = new()
        {
            MetaData = invitations.MetaData,
            Items = invitations
        };

        _logger.LogInformation("Retrieved {InvitationCount} invitations for organisation {OrganisationId}.", invitations.Count, organisationId);

        return Result<PagedResponse<OrganisationInvitationResponse>>.Success(response);
    }

    public async Task<Result<PagedResponse<OrganisationInvitationResponse>>> GetUserInvitations(GetUserInvitationsRequest request)
    {
        if (request is null)
            return Result<PagedResponse<OrganisationInvitationResponse>>.ValidationError("Provide a valid request.");
                
        string? userId = request.UserId ?? _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!Guid.TryParseExact(userId, "D", out Guid userGuid))
            return Result<PagedResponse<OrganisationInvitationResponse>>.ValidationError("Provide a valid user ID.");

        userId = userGuid.ToString("D");

        string? organisationId = null;
                
        if (request.OrganisationId is not null)
        {
            if (!Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationGuid))
                return Result<PagedResponse<OrganisationInvitationResponse>>.ValidationError("Provide a valid organisation ID.");

            organisationId = organisationGuid.ToString("D");
        }

        if (request.InvitationStatusId.HasValue && request.InvitationStatusId.Value <= 0)
            return Result<PagedResponse<OrganisationInvitationResponse>>.ValidationError("Provide a valid invitation status ID.");

        DateTime? startDate = null;
        DateTime? endDate = null;
                
        if (!string.IsNullOrWhiteSpace(request.StartDate))
        {
            if (!DateTime.TryParseExact(request.StartDate, "dd-MM-yyyy", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime parsedStartDate))
            {
                return Result<PagedResponse<OrganisationInvitationResponse>>.ValidationError("Start date must be in dd-MM-yyyy format.");
            }

            startDate = parsedStartDate.Date;
        }

        if (!string.IsNullOrWhiteSpace(request.EndDate))
        {
            if (!DateTime.TryParseExact(request.EndDate, "dd-MM-yyyy", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime parsedEndDate))
            {
                return Result<PagedResponse<OrganisationInvitationResponse>>.ValidationError("End date must be in dd-MM-yyyy format.");
            }

            endDate = parsedEndDate.Date;
        }

        if (startDate.HasValue && endDate.HasValue && startDate.Value > endDate.Value)
            return Result<PagedResponse<OrganisationInvitationResponse>>.ValidationError("Start date cannot be greater than end date.");

        _logger.LogInformation("Retrieving invitations for user {UserId}.", userId);

        ApplicationUser? user = await _userRepo.GetSingleByAsync(x => x.Id == userId, include: x => x.Include(x => x.UserType));
        if (user is null)
            return Result<PagedResponse<OrganisationInvitationResponse>>.NotFound("The user account does not exist.");

        if (user.UserType is null)
            return Result<PagedResponse<OrganisationInvitationResponse>>.Conflict("The user does not have a valid user type.");

        if (user.UserType.Code != AppConstants.UserTypes.CustomerCode)
            return Result<PagedResponse<OrganisationInvitationResponse>>.ValidationError("Only Customer accounts can receive organisation invitations.");

        if (request.UserId is null && !user.EmailConfirmed)
            return Result<PagedResponse<OrganisationInvitationResponse>>.Forbidden("Confirm your email address to retrieve your invitations.");

        if (string.IsNullOrWhiteSpace(user.NormalizedEmail))
            return Result<PagedResponse<OrganisationInvitationResponse>>.Conflict("The user account does not have a valid email address.");

        if (request.UserId is null)
        {
            if (!user.Active)
                return Result<PagedResponse<OrganisationInvitationResponse>>.Forbidden("The user account is inactive.");

            if (!user.UserType.Active)
                return Result<PagedResponse<OrganisationInvitationResponse>>.Forbidden("The user type is inactive.");

            if (!user.EmailConfirmed)
                return Result<PagedResponse<OrganisationInvitationResponse>>.Forbidden("The user's email address has not been confirmed.");
        }

        List<InvitationStatus> invitationStatuses = await _invitationStatusRepo.GetQueryable(x => x.Active).ToListAsync();

        InvitationStatus? pendingStatus = invitationStatuses.SingleOrDefault(x => x.Code == AppConstants.InvitationStatuses.PendingCode);
        if (pendingStatus is null)
            return Result<PagedResponse<OrganisationInvitationResponse>>.Conflict("An active Pending invitation status is required.");

        InvitationStatus? expiredStatus = invitationStatuses.SingleOrDefault(x => x.Code == AppConstants.InvitationStatuses.ExpiredCode);
        if (expiredStatus is null)
            return Result<PagedResponse<OrganisationInvitationResponse>>.Conflict("An active Expired invitation status is required.");

        DateTimeOffset now = _clock.GetUtcNow();
               
        IQueryable<OrganisationInvitation> query = _invitationRepo.GetQueryable(x => x.Email == user.NormalizedEmail);
                
        if (request.UserId is null)
            query = query.Where(x => x.Active);
                
        if (organisationId is not null)
            query = query.Where(x => x.OrganisationId == organisationId);
                
        if (request.InvitationStatusId.HasValue)
        {
            InvitationStatus? invitationStatus = invitationStatuses.SingleOrDefault(x => x.Id == request.InvitationStatusId.Value);

            if (invitationStatus is null)
                return Result<PagedResponse<OrganisationInvitationResponse>>.ValidationError("The selected invitation status does not exist or is inactive.");

            if (invitationStatus.Code == AppConstants.InvitationStatuses.PendingCode)
            {
                query = query.Where(x => x.InvitationStatusId == pendingStatus.Id && x.ExpiresAt > now);
            }
            else if (invitationStatus.Code == AppConstants.InvitationStatuses.ExpiredCode)
            {
                query = query.Where(x => x.InvitationStatusId == expiredStatus.Id
                    || (x.InvitationStatusId == pendingStatus.Id && x.ExpiresAt <= now));
            }
            else
            {
                query = query.Where(x => x.InvitationStatusId == invitationStatus.Id);
            }
        }
                
        if (startDate.HasValue)
            query = query.Where(x => x.CreatedAt >= startDate.Value);

        if (endDate.HasValue)
        {
            if (endDate.Value == DateTime.MaxValue.Date)
            {
                query = query.Where(x => x.CreatedAt <= DateTime.MaxValue);
            }
            else
            {
                DateTime exclusiveEndDate = endDate.Value.AddDays(1);

                query = query.Where(x => x.CreatedAt < exclusiveEndDate);
            }
        }
               
        if (!string.IsNullOrWhiteSpace(request.SearchTerm))
        {
            string searchTerm = request.SearchTerm.Trim();

            query = query.Where(x => x.Organisation.Name.Contains(searchTerm)
                || (x.Role.Name != null && x.Role.Name.Contains(searchTerm)));
        }
                
        IQueryable<OrganisationInvitationResponse> invitationQuery = query.ProjectTo<OrganisationInvitationResponse>(_mapper.ConfigurationProvider);

        PagedList<OrganisationInvitationResponse> invitations = await invitationQuery.GetPagedItems(request, x => x.InvitationId, x => x.OrderByDescending(invitation => invitation.CreatedAt));

        // Update the effective status of expired Pending invitations.
        foreach (OrganisationInvitationResponse invitation in invitations)
        {
            if (invitation.InvitationStatusId == pendingStatus.Id && invitation.ExpiresAt <= now)
            {
                invitation.InvitationStatusId = expiredStatus.Id;
                invitation.InvitationStatus = expiredStatus.Name;
            }
        }

        PagedResponse<OrganisationInvitationResponse> response = _mapper.Map<PagedResponse<OrganisationInvitationResponse>>(invitations);

        _logger.LogInformation("Retrieved {InvitationCount} invitations for user {UserId}.", invitations.Count, userId);

        return Result<PagedResponse<OrganisationInvitationResponse>>.Success(response);
    }

    public async Task<Result<string>> DeclineInvitation(InvitationTokenRequest request)
    {
        if (request is null)
            return Result<string>.ValidationError("Provide a valid request.");

        if (!Guid.TryParseExact(request.InvitationId, "D", out Guid invitationGuid))
            return Result<string>.ValidationError("Provide a valid invitation ID.");

        if (string.IsNullOrWhiteSpace(request.Token))
            return Result<string>.ValidationError("Provide a valid invitation token.");

        string invitationId = invitationGuid.ToString("D");

        _logger.LogInformation("Declining invitation {InvitationId}.", invitationId);

        try
        {
            return await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
                                
                OrganisationInvitation? invitation = await _invitationRepo.GetSingleByAsync(x => x.Id == invitationId, tracking: true,
                    include: x => x.Include(x => x.InvitationStatus));

                if (invitation is null)
                    return Result<string>.ValidationError("The invitation link is invalid.");
                                
                byte[] tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(request.Token));

                if (!CryptographicOperations.FixedTimeEquals(invitation.TokenHash, tokenHash))
                    return Result<string>.ValidationError("The invitation link is invalid.");
                                
                if (!invitation.Active)
                    return Result<string>.Conflict("The invitation is inactive.");

                if (!invitation.InvitationStatus.Active)
                    return Result<string>.Conflict("The invitation status is inactive.");

                if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.AcceptedCode)
                    return Result<string>.Conflict("The invitation has already been accepted.");

                if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.DeclinedCode)
                    return Result<string>.Conflict("The invitation has already been declined.");

                if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.RevokedCode)
                    return Result<string>.Conflict("The invitation has been revoked.");

                if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.ExpiredCode)
                    return Result<string>.Conflict("The invitation has expired.");

                if (invitation.InvitationStatus.Code != AppConstants.InvitationStatuses.PendingCode)
                    return Result<string>.Conflict("The invitation is no longer pending.");
                                
                if (invitation.ExpiresAt <= _clock.GetUtcNow())
                    return Result<string>.Conflict("The invitation has expired.");
                                
                InvitationStatus? declinedStatus = await _invitationStatusRepo.GetSingleByAsync(x => x.Code == AppConstants.InvitationStatuses.DeclinedCode && x.Active);
                if (declinedStatus is null)
                    return Result<string>.Conflict("An active declined invitation status is required.");
                                
                if (invitation.ExpiresAt <= _clock.GetUtcNow())
                    return Result<string>.Conflict("The invitation has expired.");
                                
                invitation.InvitationStatusId = declinedStatus.Id;

                await _unitOfWork.SaveChangesAsync();

                await transaction.CommitAsync();

                _logger.LogInformation("Invitation {InvitationId} declined successfully.", invitationId);

                return Result<string>.Success("Invitation declined successfully.");
            });
        }
        catch (DbUpdateConcurrencyException exception)
        {
            _logger.LogWarning(exception,
                "A concurrency conflict occurred while declining invitation {InvitationId}.", invitationId);

            return Result<string>.Conflict("The invitation information has changed. Try again.");
        }
        catch (Exception exception) when (exception.ContainsSqlServerError(1205))
        {
            _logger.LogWarning(exception,
                "A database conflict occurred while declining invitation {InvitationId}.", invitationId);

            return Result<string>.Conflict("The invitation could not be declined due to a concurrent operation. Try again.");
        }
    }

    public async Task<Result<string>> RevokeInvitation(InvitationIdRequest request)
    {
        if (request is null)
            return Result<string>.ValidationError("Provide a valid request.");

        if (!Guid.TryParseExact(request.InvitationId, "D", out Guid invitationGuid))
            return Result<string>.ValidationError("Provide a valid invitation ID.");

        string invitationId = invitationGuid.ToString("D");

        _logger.LogInformation("Revoking invitation {InvitationId}.", invitationId);

        try
        {
            return await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
                               
                OrganisationInvitation? invitation = await _invitationRepo.GetSingleByAsync(x => x.Id == invitationId, tracking: true,
                    include: x => x.Include(x => x.InvitationStatus));

                if (invitation is null)
                    return Result<string>.NotFound("Invitation not found.");
                                
                if (!await PermissionAccess.IsOrganisationAccessValid(invitation.OrganisationId, _httpContextAccessor, _unitOfWork))
                    return Result<string>.Forbidden(PermissionAccess.PermissionErrorMessage());
                                
                if (!invitation.Active)
                    return Result<string>.Conflict("The invitation is inactive.");

                if (!invitation.InvitationStatus.Active)
                    return Result<string>.Conflict("The invitation status is inactive.");

                if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.AcceptedCode)
                    return Result<string>.Conflict("The invitation has already been accepted.");

                if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.DeclinedCode)
                    return Result<string>.Conflict("The invitation has already been declined.");

                if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.RevokedCode)
                    return Result<string>.Conflict("The invitation has already been revoked.");

                if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.ExpiredCode)
                    return Result<string>.Conflict("The invitation has expired.");

                if (invitation.InvitationStatus.Code != AppConstants.InvitationStatuses.PendingCode)
                    return Result<string>.Conflict("The invitation is no longer pending.");
                               
                if (invitation.ExpiresAt <= _clock.GetUtcNow())
                    return Result<string>.Conflict("The invitation has expired.");
                                
                InvitationStatus? revokedStatus = await _invitationStatusRepo.GetSingleByAsync(x => x.Code == AppConstants.InvitationStatuses.RevokedCode && x.Active);
                if (revokedStatus is null)
                    return Result<string>.Conflict("An active revoked invitation status is required.");
                                
                if (invitation.ExpiresAt <= _clock.GetUtcNow())
                    return Result<string>.Conflict("The invitation has expired.");
                                
                invitation.InvitationStatusId = revokedStatus.Id;

                await _unitOfWork.SaveChangesAsync();

                await transaction.CommitAsync();

                _logger.LogInformation("Invitation {InvitationId} revoked successfully.", invitationId);

                return Result<string>.Success("Invitation revoked successfully.");
            });
        }
        catch (DbUpdateConcurrencyException exception)
        {
            _logger.LogWarning(exception,
                "A concurrency conflict occurred while revoking invitation {InvitationId}.", invitationId);

            return Result<string>.Conflict("The invitation information has changed. Try again.");
        }
        catch (Exception exception) when (exception.ContainsSqlServerError(1205))
        {
            _logger.LogWarning(exception,
                "A database conflict occurred while revoking invitation {InvitationId}.", invitationId);

            return Result<string>.Conflict("The invitation could not be revoked due to a concurrent operation. Try again.");
        }
    }

    public async Task<Result<string>> ResendInvitation(InvitationIdRequest request)
    {
        if (request is null)
            return Result<string>.ValidationError("Provide a valid request.");

        if (!Guid.TryParseExact(request.InvitationId, "D", out Guid invitationGuid))
            return Result<string>.ValidationError("Provide a valid invitation ID.");

        string invitationId = invitationGuid.ToString("D");

        _logger.LogInformation("Resending invitation {InvitationId}.", invitationId);

        OrganisationInvitationEmailRequest? emailRequest = null;

        try
        {
            Result<string> result = await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                emailRequest = null;

                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
                                
                OrganisationInvitation? invitation = await _invitationRepo.GetSingleByAsync(x => x.Id == invitationId, tracking: true,
                    include: x => x.Include(x => x.Organisation).Include(x => x.Role).ThenInclude(x => x.RoleType)
                        .Include(x => x.InvitationStatus));

                if (invitation is null)
                    return Result<string>.NotFound("Invitation not found.");
                                
                if (!await PermissionAccess.IsOrganisationAccessValid(invitation.OrganisationId, _httpContextAccessor, _unitOfWork))
                    return Result<string>.Forbidden(PermissionAccess.PermissionErrorMessage());

                if (!invitation.Active)
                    return Result<string>.Conflict("The invitation is inactive.");

                if (!invitation.InvitationStatus.Active)
                    return Result<string>.Conflict("The invitation status is inactive.");

                if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.AcceptedCode)
                    return Result<string>.Conflict("The invitation has already been accepted.");

                if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.DeclinedCode)
                    return Result<string>.Conflict("The invitation has already been declined.");

                if (invitation.InvitationStatus.Code == AppConstants.InvitationStatuses.RevokedCode)
                    return Result<string>.Conflict("The invitation has been revoked.");

                if (invitation.InvitationStatus.Code != AppConstants.InvitationStatuses.PendingCode
                    && invitation.InvitationStatus.Code != AppConstants.InvitationStatuses.ExpiredCode)
                    return Result<string>.Conflict("Only pending or expired invitations can be resent.");
                                
                if (!invitation.Organisation.Active)
                    return Result<string>.Conflict("The inviting organisation is inactive.");
                                
                if (!invitation.Role.Active)
                    return Result<string>.Conflict("The assigned role is inactive.");

                if (!invitation.Role.RoleType.Active)
                    return Result<string>.Conflict("The assigned role type is inactive.");

                if (invitation.Role.RoleType.Code != AppConstants.RoleTypes.OrganisationCode)
                    return Result<string>.Conflict("The assigned role is not an organisation role.");

                if (invitation.Role.Code == AppConstants.Roles.OwnerCode)
                    return Result<string>.Forbidden("The Owner role cannot be assigned through an invitation.");
                                
                ApplicationUser? user = await _userRepo.GetSingleByAsync(x => x.NormalizedEmail == invitation.Email, include: x => x.Include(x => x.UserType));
                if (user is not null)
                {                    
                    if (!user.Active)
                        return Result<string>.Conflict($"The account associated with {invitation.Email} is inactive.");

                    if (!user.UserType.Active)
                        return Result<string>.Conflict($"The user type associated with {invitation.Email} is inactive.");

                    if (user.UserType.Code != AppConstants.UserTypes.CustomerCode)
                        return Result<string>.ValidationError($"The account associated with {invitation.Email} is not a Customer account.");
                                        
                    bool isOrganisationMember = await _membershipRepo.GetQueryable(x => x.OrganisationId == invitation.OrganisationId
                        && x.UserId == user.Id && x.Active).AnyAsync();

                    if (isOrganisationMember)
                        return Result<string>.Conflict($"{invitation.Email} is already a member of this organisation.");
                }

                InvitationStatus? pendingStatus = await _invitationStatusRepo.GetSingleByAsync(x => x.Code == AppConstants.InvitationStatuses.PendingCode && x.Active);
                if (pendingStatus is null)
                    return Result<string>.Conflict("An active pending invitation status is required.");

                DateTimeOffset now = _clock.GetUtcNow();

                // Retrieve other pending invitations for the same recipient and organisation.
                List<OrganisationInvitation> pendingInvitations = await _invitationRepo.GetQueryable(x => x.Id != invitationId
                    && x.OrganisationId == invitation.OrganisationId
                    && x.Email == invitation.Email
                    && x.Active
                    && x.InvitationStatusId == pendingStatus.Id, tracking: true).ToListAsync();

                // Prevent multiple valid pending invitations for the same recipient.
                if (pendingInvitations.Any(x => x.ExpiresAt > now))
                    return Result<string>.Conflict($"Another pending invitation already exists for {invitation.Email}.");

                // Update other expired pending invitations.
                if (pendingInvitations.Count > 0)
                {
                    InvitationStatus? expiredStatus = await _invitationStatusRepo.GetSingleByAsync(x => x.Code == AppConstants.InvitationStatuses.ExpiredCode && x.Active);

                    if (expiredStatus is null)
                        return Result<string>.Conflict("An active expired invitation status is required.");

                    foreach (OrganisationInvitation pendingInvitation in pendingInvitations)
                    {
                        pendingInvitation.InvitationStatusId = expiredStatus.Id;
                    }
                }
                                
                string token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(64));
                byte[] tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
                                
                invitation.TokenHash = tokenHash;
                invitation.ExpiresAt = now.AddDays(InvitationLifetimeDays);
                invitation.InvitationStatusId = pendingStatus.Id;

                await _unitOfWork.SaveChangesAsync();

                emailRequest = new OrganisationInvitationEmailRequest
                {
                    InvitationId = invitation.Id,
                    Email = user?.Email ?? invitation.Email,
                    OrganisationName = invitation.Organisation.Name,
                    RoleName = invitation.Role.Name!,
                    Token = token,
                    ExpiresAt = invitation.ExpiresAt
                };

                await transaction.CommitAsync();

                return Result<string>.Success(invitation.Id);
            });

            if (!result.IsSuccess)
                return result;

            if (emailRequest is not null)
            {
                try
                {
                    _serviceFactory.GetService<IBackgroundTaskQueue>().Enqueue<SendOrganisationInvitationEmailTask, OrganisationInvitationEmailRequest>(emailRequest);
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception, "Invitation email could not be queued for invitation {InvitationId}.", emailRequest.InvitationId);
                }
            }

            _logger.LogInformation("Invitation {InvitationId} renewed successfully.", invitationId);

            return result;
        }
        catch (DbUpdateConcurrencyException exception)
        {
            _logger.LogWarning(exception, "A concurrency conflict occurred while resending invitation {InvitationId}.", invitationId);

            return Result<string>.Conflict("The invitation information has changed. Try again.");
        }
        catch (Exception exception) when (exception.ContainsSqlServerError(1205)
            || exception.ContainsSqlServerError(2601)
            || exception.ContainsSqlServerError(2627))
        {
            _logger.LogWarning(exception, "A database conflict occurred while resending invitation {InvitationId}.", invitationId);

            return Result<string>.Conflict("The invitation could not be resent due to a concurrent operation. Try again.");
        }
    }

    public async Task<Result<InvitationStatisticsResponse>> GetInvitationStatistics(GetInvitationStatisticsRequest request)
    {
        if (request is null)
            return Result<InvitationStatisticsResponse>.ValidationError("Provide a valid request.");

        if (!Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationGuid))
            return Result<InvitationStatisticsResponse>.ValidationError("Provide a valid organisation ID.");

        string organisationId = organisationGuid.ToString("D");

        string? roleId = null;
               
        if (request.RoleId is not null)
        {
            if (!Guid.TryParseExact(request.RoleId, "D", out Guid roleGuid))
                return Result<InvitationStatisticsResponse>.ValidationError("Provide a valid role ID.");

            roleId = roleGuid.ToString("D");
        }

        DateTime? startDate = null;
        DateTime? endDate = null;

        // Validate the start date.
        if (request.StartDate is not null)
        {
            if (!DateTime.TryParseExact(request.StartDate, "dd-MM-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsedStartDate))
                return Result<InvitationStatisticsResponse>.ValidationError("Provide a valid start date in dd-MM-yyyy format.");

            startDate = parsedStartDate.Date;
        }
                
        if (request.EndDate is not null)
        {
            if (!DateTime.TryParseExact(request.EndDate, "dd-MM-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsedEndDate))
                return Result<InvitationStatisticsResponse>.ValidationError("Provide a valid end date in dd-MM-yyyy format.");

            endDate = parsedEndDate.Date;
        }

        if (startDate.HasValue && endDate.HasValue && startDate.Value > endDate.Value)
            return Result<InvitationStatisticsResponse>.ValidationError("Start date cannot be greater than end date.");

        _logger.LogInformation("Retrieving invitation statistics for organisation {OrganisationId}.", organisationId);

        // Validate access to the organisation.
        if (!await PermissionAccess.IsOrganisationAccessValid(organisationId, _httpContextAccessor, _unitOfWork))
            return Result<InvitationStatisticsResponse>.Forbidden(PermissionAccess.PermissionErrorMessage());

        // Validate the organisation.
        Organisation? organisation = await _organisationRepo.GetSingleByAsync(x => x.Id == organisationId);

        if (organisation is null)
            return Result<InvitationStatisticsResponse>.NotFound("Organisation not found.");

        List<InvitationStatus> invitationStatuses = await _invitationStatusRepo.GetQueryable(x => x.Active).ToListAsync();

        InvitationStatus? pendingStatus = invitationStatuses.SingleOrDefault(x => x.Code == AppConstants.InvitationStatuses.PendingCode);

        InvitationStatus? acceptedStatus = invitationStatuses.SingleOrDefault(x => x.Code == AppConstants.InvitationStatuses.AcceptedCode);

        InvitationStatus? declinedStatus = invitationStatuses.SingleOrDefault(x => x.Code == AppConstants.InvitationStatuses.DeclinedCode);

        InvitationStatus? revokedStatus = invitationStatuses.SingleOrDefault(x => x.Code == AppConstants.InvitationStatuses.RevokedCode);

        InvitationStatus? expiredStatus = invitationStatuses.SingleOrDefault(x => x.Code == AppConstants.InvitationStatuses.ExpiredCode);

        if (pendingStatus is null)
            return Result<InvitationStatisticsResponse>.Conflict("An active pending invitation status is required.");

        if (acceptedStatus is null)
            return Result<InvitationStatisticsResponse>.Conflict("An active accepted invitation status is required.");

        if (declinedStatus is null)
            return Result<InvitationStatisticsResponse>.Conflict("An active declined invitation status is required.");

        if (revokedStatus is null)
            return Result<InvitationStatisticsResponse>.Conflict("An active revoked invitation status is required.");

        if (expiredStatus is null)
            return Result<InvitationStatisticsResponse>.Conflict("An active expired invitation status is required.");

        DateTimeOffset now = _clock.GetUtcNow();
                
        IQueryable<OrganisationInvitation> query = _invitationRepo.GetQueryable(x => x.OrganisationId == organisationId);
                
        if (roleId is not null)
            query = query.Where(x => x.RoleId == roleId);
                
        if (request.Active.HasValue)
            query = query.Where(x => x.Active == request.Active.Value);

        if (startDate.HasValue)
            query = query.Where(x => x.CreatedAt >= startDate.Value);

        if (endDate.HasValue)
        {
            if (endDate.Value == DateTime.MaxValue.Date)
            {
                query = query.Where(x => x.CreatedAt <= DateTime.MaxValue);
            }
            else
            {
                DateTime exclusiveEndDate = endDate.Value.AddDays(1);

                query = query.Where(x => x.CreatedAt < exclusiveEndDate);
            }
        }
                
        InvitationStatisticsResponse? statistics = await query.GroupBy(x => 1)
            .Select(x => new InvitationStatisticsResponse
            {
                TotalInvitations = x.LongCount(),

                PendingInvitations = x.LongCount(invitation => invitation.InvitationStatusId == pendingStatus.Id
                    && invitation.ExpiresAt > now),

                AcceptedInvitations = x.LongCount(invitation => invitation.InvitationStatusId == acceptedStatus.Id),

                DeclinedInvitations = x.LongCount(invitation => invitation.InvitationStatusId == declinedStatus.Id),

                RevokedInvitations = x.LongCount(invitation => invitation.InvitationStatusId == revokedStatus.Id),

                ExpiredInvitations = x.LongCount(invitation => invitation.InvitationStatusId == expiredStatus.Id
                    || (invitation.InvitationStatusId == pendingStatus.Id && invitation.ExpiresAt <= now)),

                ActiveInvitations = x.LongCount(invitation => invitation.Active),

                InactiveInvitations = x.LongCount(invitation => !invitation.Active)
            }).SingleOrDefaultAsync();

        statistics ??= new InvitationStatisticsResponse();

        _logger.LogInformation("Retrieved invitation statistics for organisation {OrganisationId} with {TotalInvitations} invitations.",
            organisationId, statistics.TotalInvitations);

        return Result<InvitationStatisticsResponse>.Success(statistics);
    }

    public async Task<Result<PagedResponse<OrganisationInvitationsResponse>>> GetOrganisationInvitations(GetOrganisationInvitationsRequest request)
    {
        if (request is null)
            return Result<PagedResponse<OrganisationInvitationsResponse>>.ValidationError("Provide a valid request.");

        string? organisationId = null;
        string? roleId = null;
                
        if (request.OrganisationId is not null)
        {
            if (!Guid.TryParseExact(request.OrganisationId, "D", out Guid organisationGuid))
                return Result<PagedResponse<OrganisationInvitationsResponse>>.ValidationError("Provide a valid organisation ID.");

            organisationId = organisationGuid.ToString("D");
        }
                
        if (request.RoleId is not null)
        {
            if (!Guid.TryParseExact(request.RoleId, "D", out Guid roleGuid))
                return Result<PagedResponse<OrganisationInvitationsResponse>>.ValidationError("Provide a valid role ID.");

            roleId = roleGuid.ToString("D");
        }
                
        if (request.InvitationStatusId.HasValue && request.InvitationStatusId.Value <= 0)
            return Result<PagedResponse<OrganisationInvitationsResponse>>.ValidationError("Provide a valid invitation status ID.");

        DateTime? startDate = null;
        DateTime? endDate = null;

        if (request.StartDate is not null)
        {
            if (!DateTime.TryParseExact(request.StartDate, "dd-MM-yyyy",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsedStartDate))
                return Result<PagedResponse<OrganisationInvitationsResponse>>.ValidationError("Provide a valid start date in dd-MM-yyyy format.");

            startDate = parsedStartDate.Date;
        }

        if (request.EndDate is not null)
        {
            if (!DateTime.TryParseExact(request.EndDate, "dd-MM-yyyy",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsedEndDate))
                return Result<PagedResponse<OrganisationInvitationsResponse>>.ValidationError("Provide a valid end date in dd-MM-yyyy format.");

            endDate = parsedEndDate.Date;
        }

        if (startDate.HasValue && endDate.HasValue && startDate.Value > endDate.Value)
            return Result<PagedResponse<OrganisationInvitationsResponse>>.ValidationError("Start date cannot be greater than end date.");

        _logger.LogInformation("Retrieving organisations and their invitations.");
                
        List<InvitationStatus> invitationStatuses = await _invitationStatusRepo.GetQueryable(x => x.Active).ToListAsync();

        InvitationStatus? pendingStatus = invitationStatuses.SingleOrDefault(x => x.Code == AppConstants.InvitationStatuses.PendingCode);

        InvitationStatus? acceptedStatus = invitationStatuses.SingleOrDefault(x => x.Code == AppConstants.InvitationStatuses.AcceptedCode);

        InvitationStatus? declinedStatus = invitationStatuses.SingleOrDefault(x => x.Code == AppConstants.InvitationStatuses.DeclinedCode);

        InvitationStatus? revokedStatus = invitationStatuses.SingleOrDefault(x => x.Code == AppConstants.InvitationStatuses.RevokedCode);

        InvitationStatus? expiredStatus = invitationStatuses.SingleOrDefault(x => x.Code == AppConstants.InvitationStatuses.ExpiredCode);

        if (pendingStatus is null)
            return Result<PagedResponse<OrganisationInvitationsResponse>>.Conflict("An active pending invitation status is required.");

        if (acceptedStatus is null)
            return Result<PagedResponse<OrganisationInvitationsResponse>>.Conflict("An active accepted invitation status is required.");

        if (declinedStatus is null)
            return Result<PagedResponse<OrganisationInvitationsResponse>>.Conflict("An active declined invitation status is required.");

        if (revokedStatus is null)
            return Result<PagedResponse<OrganisationInvitationsResponse>>.Conflict("An active revoked invitation status is required.");

        if (expiredStatus is null)
            return Result<PagedResponse<OrganisationInvitationsResponse>>.Conflict("An active expired invitation status is required.");
                
        InvitationStatus? invitationStatus = null;

        if (request.InvitationStatusId.HasValue)
        {
            invitationStatus = invitationStatuses.SingleOrDefault(x => x.Id == request.InvitationStatusId.Value);

            if (invitationStatus is null)
                return Result<PagedResponse<OrganisationInvitationsResponse>>.ValidationError("The invitation status is invalid or inactive.");
        }

        DateTimeOffset now = _clock.GetUtcNow();
                
        IQueryable<Organisation> organisationQuery = _organisationRepo.GetQueryable(x => organisationId == null || x.Id == organisationId);

        if (request.OrganisationActive.HasValue)
            organisationQuery = organisationQuery.Where(x => x.Active == request.OrganisationActive.Value);

        IQueryable<OrganisationInvitation> invitationQuery = _invitationRepo.GetQueryable(x => organisationId == null || x.OrganisationId == organisationId);
               
        if (roleId is not null)
            invitationQuery = invitationQuery.Where(x => x.RoleId == roleId);

        if (request.InvitationActive.HasValue)
            invitationQuery = invitationQuery.Where(x => x.Active == request.InvitationActive.Value);

        if (invitationStatus is not null)
        {
            if (invitationStatus.Id == pendingStatus.Id)
            {
                invitationQuery = invitationQuery.Where(x => x.InvitationStatusId == pendingStatus.Id && x.ExpiresAt > now);
            }
            else if (invitationStatus.Id == expiredStatus.Id)
            {
                invitationQuery = invitationQuery.Where(x => x.InvitationStatusId == expiredStatus.Id || (x.InvitationStatusId == pendingStatus.Id
                        && x.ExpiresAt <= now));
            }
            else
            {
                invitationQuery = invitationQuery.Where(x => x.InvitationStatusId == invitationStatus.Id);
            }
        }
                
        if (startDate.HasValue)
            invitationQuery = invitationQuery.Where(x => x.CreatedAt >= startDate.Value);

        if (endDate.HasValue)
        {
            if (endDate.Value == DateTime.MaxValue.Date)
            {
                invitationQuery = invitationQuery.Where(x => x.CreatedAt <= DateTime.MaxValue);
            }
            else
            {
                DateTime exclusiveEndDate = endDate.Value.AddDays(1);

                invitationQuery = invitationQuery.Where(x => x.CreatedAt < exclusiveEndDate);
            }
        }

        if (!string.IsNullOrWhiteSpace(request.SearchTerm))
        {
            string searchTerm = request.SearchTerm.Trim();

            invitationQuery = invitationQuery.Where(x => x.Organisation.Name.Contains(searchTerm)
                || x.Email.Contains(searchTerm)
                || (x.Role.Name != null && x.Role.Name.Contains(searchTerm)));

            organisationQuery = organisationQuery.Where(
                x => x.Name.Contains(searchTerm)
                || invitationQuery.Any(invitation => invitation.OrganisationId == x.Id));
        }

        // Determine whether invitation-specific filters have been supplied.
        bool hasInvitationFilters = roleId is not null
            || request.InvitationStatusId.HasValue
            || request.InvitationActive.HasValue
            || startDate.HasValue
            || endDate.HasValue;

        // Retrieve only organisations with matching invitations when invitation filters are supplied.
        if (hasInvitationFilters)
            organisationQuery = organisationQuery.Where(
                x => invitationQuery.Any(invitation => invitation.OrganisationId == x.Id));

        // Retrieve the paginated organisations.
        PagedList<OrganisationInvitationsResponse> organisations = await organisationQuery
            .ProjectTo<OrganisationInvitationsResponse>(_mapper.ConfigurationProvider)
            .GetPagedItems(request, x => x.OrganisationId,
                x => x.OrderBy(organisation => organisation.OrganisationName));

        // Map the paginated organisations.
        PagedResponse<OrganisationInvitationsResponse> response =
            _mapper.Map<PagedResponse<OrganisationInvitationsResponse>>(organisations);

        // Retrieve the IDs of organisations on the current page.
        List<string> organisationIds = organisations
            .Select(x => x.OrganisationId).ToList();

        if (organisationIds.Count == 0)
        {
            _logger.LogInformation("No organisations matched the invitation filters.");

            return Result<PagedResponse<OrganisationInvitationsResponse>>.Success(response);
        }

        // Restrict invitations to organisations on the current page.
        invitationQuery = invitationQuery.Where(
            x => organisationIds.Contains(x.OrganisationId));

        // Retrieve invitation statistics for the organisations.
        List<OrganisationInvitationsResponse> organisationStatistics = await invitationQuery
            .GroupBy(x => x.OrganisationId)
            .Select(x => new OrganisationInvitationsResponse
            {
                OrganisationId = x.Key,

                Statistics = new InvitationStatisticsResponse
                {
                    TotalInvitations = x.LongCount(),

                    PendingInvitations = x.LongCount(invitation =>
                        invitation.InvitationStatusId == pendingStatus.Id
                        && invitation.ExpiresAt > now),

                    AcceptedInvitations = x.LongCount(invitation =>
                        invitation.InvitationStatusId == acceptedStatus.Id),

                    DeclinedInvitations = x.LongCount(invitation =>
                        invitation.InvitationStatusId == declinedStatus.Id),

                    RevokedInvitations = x.LongCount(invitation =>
                        invitation.InvitationStatusId == revokedStatus.Id),

                    ExpiredInvitations = x.LongCount(invitation =>
                        invitation.InvitationStatusId == expiredStatus.Id
                        || (invitation.InvitationStatusId == pendingStatus.Id
                            && invitation.ExpiresAt <= now)),

                    ActiveInvitations = x.LongCount(invitation => invitation.Active),

                    InactiveInvitations = x.LongCount(invitation => !invitation.Active)
                }
            }).ToListAsync();

        // Retrieve the ten most recent matching invitations per organisation.
        List<OrganisationInvitationResponse> invitations = await invitationQuery
            .Where(x => invitationQuery.LongCount(invitation =>
                invitation.OrganisationId == x.OrganisationId
                && (invitation.CreatedAt > x.CreatedAt
                    || (invitation.CreatedAt == x.CreatedAt
                        && string.Compare(invitation.Id, x.Id) > 0))) < 10)
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .ProjectTo<OrganisationInvitationResponse>(_mapper.ConfigurationProvider)
            .ToListAsync();

        // Update the effective status of expired pending invitations.
        foreach (OrganisationInvitationResponse invitation in invitations
            .Where(x => x.InvitationStatusId == pendingStatus.Id && x.ExpiresAt <= now))
        {
            invitation.InvitationStatusId = expiredStatus.Id;
            invitation.InvitationStatus = expiredStatus.Name;
        }

        // Assign the statistics and invitations to their respective organisations.
        response.Items = organisations
            .GroupJoin(organisationStatistics,
                organisation => organisation.OrganisationId,
                statistics => statistics.OrganisationId,
                (organisation, statistics) => new OrganisationInvitationsResponse
                {
                    OrganisationId = organisation.OrganisationId,
                    OrganisationName = organisation.OrganisationName,
                    Active = organisation.Active,
                    Statistics = statistics.Select(x => x.Statistics)
                        .SingleOrDefault() ?? new InvitationStatisticsResponse()
                })
            .GroupJoin(invitations,
                organisation => organisation.OrganisationId,
                invitation => invitation.OrganisationId,
                (organisation, organisationInvitations) => new OrganisationInvitationsResponse
                {
                    OrganisationId = organisation.OrganisationId,
                    OrganisationName = organisation.OrganisationName,
                    Active = organisation.Active,
                    Statistics = organisation.Statistics,
                    Invitations = organisationInvitations.ToList()
                }).ToList();

        _logger.LogInformation(
            "Retrieved {OrganisationCount} organisations and their invitations.",
            organisations.Count);

        return Result<PagedResponse<OrganisationInvitationsResponse>>.Success(response);
    }
}