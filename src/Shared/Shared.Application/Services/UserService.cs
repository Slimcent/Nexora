using AutoMapper;
using AutoMapper.QueryableExtensions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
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
using Nexora.Models.Entities.Shared;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Pagination;
using Nexora.Models.Results;
using Shared.Application.BackgroundTasks;
using Shared.Application.Extensions;
using Shared.Application.Infrastructures;
using Shared.Application.Interfaces;
using System.Data;
using System.Globalization;
using System.Security.Claims;

namespace Shared.Application.Services
{
    public class UserService : IUserService
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IRepository<ApplicationUser> _userRepo;
        private readonly IRepository<ApplicationRole> _roleRepo;
        private readonly IRepository<ApplicationUserRole> _userRoleRepo;
        private readonly IRepository<OrganisationMembership> _membershipRepo;
        private readonly IRepository<UserClaimBlacklist> _userClaimBlacklistRepo;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IMapper _mapper;
        private readonly IServiceFactory _serviceFactory;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<UserService> _logger;

        public UserService(IServiceFactory serviceFactory)
        {
            _serviceFactory = serviceFactory;
            _userManager = serviceFactory.GetService<UserManager<ApplicationUser>>();
            _unitOfWork = serviceFactory.GetService<IUnitOfWork>();
            _roleRepo = _unitOfWork.GetRepository<ApplicationRole>();
            _userRepo = _unitOfWork.GetRepository<ApplicationUser>();
            _userRoleRepo = _unitOfWork.GetRepository<ApplicationUserRole>();
            _membershipRepo = _unitOfWork.GetRepository<OrganisationMembership>();
            _userClaimBlacklistRepo = _unitOfWork.GetRepository<UserClaimBlacklist>();
            _mapper = serviceFactory.GetService<IMapper>();
            _logger = serviceFactory.GetService<ILogger<UserService>>();
            _httpContextAccessor = serviceFactory.GetService<IHttpContextAccessor>();
        }

        public async Task<Result<string>> CreateUser(CreateUserRequest request, Func<ApplicationUser, ApplicationRole, UserType, Result<bool>> configureUser)
        {
            if (request is null || string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password)
                || !Guid.TryParseExact(request.RoleId, "D", out Guid roleId))
            {
                return Result<string>.ValidationError("Invalid user creation request.");
            }

            string email = request.Email.Trim();
            CreateUserEmailRequest? emailRequest = null;
            Result<string> result = await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                emailRequest = null;
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
                string requestedRoleId = roleId.ToString();
                if (_unitOfWork.UsesSqlServer)
                {
                    await _unitOfWork.AcquireRoleWriteLockAsync(requestedRoleId, CancellationToken.None);
                }

                if (await _userManager.FindByEmailAsync(email) is not null)
                {
                    return Result<string>.Conflict("A user already uses the supplied email address.");
                }

                ApplicationRole? role = await _roleRepo.GetQueryable(x => x.Id == requestedRoleId).Include(x => x.RoleType).SingleOrDefaultAsync();
                if (role is null)
                {
                    return Result<string>.NotFound("The role does not exist.");
                }

                UserType? userType = await _unitOfWork.GetRepository<UserType>().GetSingleByAsync(x => x.Id == request.UserTypeId && x.Active);
                if (userType is null)
                {
                    return Result<string>.ValidationError("The user type and role are incompatible with this account creation request.");
                }

                Gender? gender = await _unitOfWork.GetRepository<Gender>().GetSingleByAsync(x => x.Id == request.GenderId && x.Active);
                if (gender is null)
                {
                    return Result<string>.ValidationError("Invalid gender specified.");
                }

                ApplicationUser user = _mapper.Map<ApplicationUser>(request);
                Result<bool> configured = configureUser(user, role, userType);
                if (!configured.IsSuccess)
                {
                    return Result<string>.FromFailure(configured);
                }

                IdentityResult creation = await _userManager.CreateAsync(user, request.Password);
                if (!creation.Succeeded)
                {
                    _logger.LogWarning("Identity rejected account creation with codes {IdentityErrorCodes}.", string.Join(", ", creation.Errors.Select(x => x.Code)));
                    if (creation.Errors.Any(x => x.Code is "DuplicateEmail" or "DuplicateUserName"))
                    {
                        return Result<string>.Conflict("A user already uses the supplied email address.");
                    }

                    return Result<string>.ValidationError(string.Join("\n", creation.Errors.Select(x => x.Description)));
                }

                emailRequest = _mapper.Map<CreateUserEmailRequest>(user);
                await transaction.CommitAsync();
                return Result<string>.Created(email);
            });

            if (result.IsSuccess && emailRequest is not null)
            {
                _logger.LogInformation("Created account {UserId} for user type {UserTypeId}.", emailRequest.UserId, request.UserTypeId);
                try
                {
                    _serviceFactory.GetService<IBackgroundTaskQueue>().Enqueue<SendCreateUserEmailTask, CreateUserEmailRequest>(emailRequest);
                }
                catch (Exception)
                {
                    _logger.LogError("Account creation email could not be queued for user {UserId}.", emailRequest.UserId);
                }
            }

            return result;
        }

        public async Task<Result<string>> CreateUsers<TRequest>(IEnumerable<TRequest> requests, Func<TRequest, ApplicationUser, ApplicationRole, UserType, Result<bool>> configureUser) where TRequest : CreateUserRequest
        {
            List<TRequest> userRequests = requests?.ToList() ?? [];
            if (userRequests.Count == 0 || userRequests.Any(x => x is null || string.IsNullOrWhiteSpace(x.Email) || !Guid.TryParseExact(x.RoleId, "D", out _)))
            {
                return Result<string>.ValidationError("Provide at least one valid user creation request.");
            }

            List<string> emails = userRequests.Select(x => _userManager.NormalizeEmail(x.Email.Trim())!).ToList();
            if (emails.Distinct(StringComparer.OrdinalIgnoreCase).Count() != emails.Count)
            {
                return Result<string>.Conflict("An email address occurs more than once in the upload.");
            }

            List<string> roleIds = userRequests.Select(x => Guid.Parse(x.RoleId).ToString()).Distinct().Order(StringComparer.Ordinal).ToList();
            List<CreateUserEmailRequest> emailsToQueue = [];
            Result<string> result = await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                emailsToQueue.Clear();
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
                if (_unitOfWork.UsesSqlServer)
                {
                    foreach (string roleId in roleIds)
                    {
                        await _unitOfWork.AcquireRoleWriteLockAsync(roleId, CancellationToken.None);
                    }
                }

                if (await _userManager.Users.AnyAsync(x => x.NormalizedEmail != null && emails.Contains(x.NormalizedEmail)))
                {
                    return Result<string>.Conflict("One or more users in the upload already exist.");
                }

                List<ApplicationRole> roles = await _roleRepo.GetQueryable(x => roleIds.Contains(x.Id)).Include(x => x.RoleType).ToListAsync();
                List<long> typeIds = userRequests.Select(x => (long)x.UserTypeId).Distinct().ToList();
                List<long> genderIds = userRequests.Select(x => (long)x.GenderId).Distinct().ToList();
                List<UserType> userTypes = await _unitOfWork.GetRepository<UserType>().GetQueryable(x => x.Active && typeIds.Contains(x.Id)).ToListAsync();
                List<long> genders = await _unitOfWork.GetRepository<Gender>().GetQueryable(x => x.Active && genderIds.Contains(x.Id)).Select(x => x.Id).ToListAsync();

                foreach (TRequest request in userRequests)
                {
                    string roleId = Guid.Parse(request.RoleId).ToString();
                    ApplicationRole? role = roles.Find(x => x.Id == roleId);
                    if (role is null)
                    {
                        return Result<string>.NotFound("One or more requested roles do not exist.");
                    }

                    UserType? userType = userTypes.Find(x => x.Id == request.UserTypeId);
                    if (userType is null)
                    {
                        return Result<string>.ValidationError("One or more requested user types are invalid.");
                    }

                    if (!genders.Contains(request.GenderId))
                    {
                        return Result<string>.ValidationError("One or more specified genders are invalid.");
                    }

                    ApplicationUser user = _mapper.Map<ApplicationUser>((CreateUserRequest)request);
                    Result<bool> configured = configureUser(request, user, role, userType);
                    if (!configured.IsSuccess)
                    {
                        return Result<string>.FromFailure(configured);
                    }

                    string password = AuthExtension.GenerateRandomPassword(_userManager.Options.Password);
                    IdentityResult creation = await _userManager.CreateAsync(user, password);
                    if (!creation.Succeeded)
                    {
                        return creation.Errors.Any(x => x.Code is "DuplicateEmail" or "DuplicateUserName")
                            ? Result<string>.Conflict("One or more users in the upload already exist.")
                            : Result<string>.ValidationError(string.Join("\n", creation.Errors.Select(x => x.Description)));
                    }

                    emailsToQueue.Add(_mapper.Map<CreateUserEmailRequest>(user));
                }

                await transaction.CommitAsync();
                return Result<string>.Created($"{userRequests.Count} users created successfully.");
            });

            if (result.IsSuccess)
            {
                try
                {
                    _serviceFactory.GetService<IBackgroundTaskQueue>().EnqueueRange<SendCreateUserEmailTask, CreateUserEmailRequest>(emailsToQueue);
                }
                catch (Exception)
                {
                    _logger.LogError("Account creation emails could not be queued for {UserCount} users.", emailsToQueue.Count);
                }
            }

            return result;
        }

        public async Task<Result<LoggedInUserResponse>> UserLogin(LoginRequest request)
        {
            string email = request.Email.Trim();
            string? normalizedEmail = _userManager.NormalizeEmail(email);

            IAuditTrailService audits = _serviceFactory.GetService<IAuditTrailService>();

            ApplicationUser? user = await _userRepo.GetSingleByAsync(x => x.NormalizedEmail == normalizedEmail, tracking: true,
                include: x => x.Include(x => x.UserType));

            if (user is null)
            {
                await audits.RecordAuthenticationEvent("LoginFailed", AppConstants.AuditOutcomes.FailedCode, "Invalid credentials.", attemptedUsername: email);
                return Result<LoggedInUserResponse>.Unauthorized("Invalid credentials.");
            }

            if (!user.Active)
            {
                await audits.RecordAuthenticationEvent("LoginFailed", AppConstants.AuditOutcomes.DeniedCode, "Account is inactive.", user);
                return Result<LoggedInUserResponse>.Forbidden("Account is inactive.");
            }

            if (await _userManager.IsLockedOutAsync(user))
            {
                await audits.RecordAuthenticationEvent("LoginRejectedLocked", AppConstants.AuditOutcomes.DeniedCode, "Account is locked.", user);
                return Result<LoggedInUserResponse>.Unauthorized("Invalid credentials.");
            }

            SignInManager<ApplicationUser> signInManager = _serviceFactory.GetService<SignInManager<ApplicationUser>>();

            SignInResult signIn = await signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);

            if (signIn.IsLockedOut)
            {
                await audits.RecordAuthenticationEvent("AccountLocked", AppConstants.AuditOutcomes.DeniedCode, "Sign-in failure triggered account lockout.", user);
                return Result<LoggedInUserResponse>.Unauthorized("Invalid credentials.");
            }

            if (!signIn.Succeeded)
            {
                await audits.RecordAuthenticationEvent("LoginFailed", AppConstants.AuditOutcomes.FailedCode, "Invalid credentials.", user);
                return Result<LoggedInUserResponse>.Unauthorized("Invalid credentials.");
            }

            if (user.UserType is not { Active: true })
            {
                await audits.RecordAuthenticationEvent("LoginFailed", AppConstants.AuditOutcomes.DeniedCode, "User type is inactive.", user);
                return Result<LoggedInUserResponse>.Forbidden("User type is inactive.");
            }

            bool isStaff = user.UserType.Code == AppConstants.UserTypes.StaffCode;
            bool isCustomer = user.UserType.Code == AppConstants.UserTypes.CustomerCode;

            if (!isStaff && !isCustomer)
            {
                await audits.RecordAuthenticationEvent("LoginFailed", AppConstants.AuditOutcomes.DeniedCode, "Invalid user type.", user);
                return Result<LoggedInUserResponse>.Forbidden("Invalid user type.");
            }

            ApplicationUserRole? userRole = null;

            // Retrieve the platform role assigned to the staff.
            if (isStaff)
            {
                userRole = await _userRoleRepo.GetQueryable(x => x.UserId == user.Id && x.OrganisationMembershipId == null && x.Active
                    && x.Role.Active && x.Role.RoleType.Active
                    && x.Role.RoleType.Code == AppConstants.RoleTypes.PlatformCode)
                    .Include(x => x.Role).ThenInclude(x => x.RoleClaims)
                    .SingleOrDefaultAsync();
            }

            // Retrieve the organisation role assigned to the customer.
            if (isCustomer)
            {
                userRole = await _unitOfWork.ExecuteWithStrategyAsync(async () =>
                {
                    await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

                    // Retrieve the role assigned to the current organisation membership.
                    ApplicationUserRole? organisationRole = await _userRoleRepo.GetQueryable(x => x.UserId == user.Id
                        && x.OrganisationMembershipId != null && x.Active
                        && x.OrganisationMembership!.Active
                        && x.OrganisationMembership.Organisation.Active
                        && x.OrganisationMembership.IsCurrent
                        && x.Role.Active && x.Role.RoleType.Active
                        && x.Role.RoleType.Code == AppConstants.RoleTypes.OrganisationCode)
                        .Include(x => x.OrganisationMembership)
                        .Include(x => x.Role).ThenInclude(x => x.RoleClaims)
                        .SingleOrDefaultAsync();

                    // Automatically select an eligible organisation when no valid current organisation exists.
                    if (organisationRole is null)
                    {
                        organisationRole = await _userRoleRepo.GetQueryable(x => x.UserId == user.Id
                            && x.OrganisationMembershipId != null && x.Active
                            && x.OrganisationMembership!.Active
                            && x.OrganisationMembership.Organisation.Active
                            && x.Role.Active && x.Role.RoleType.Active
                            && x.Role.RoleType.Code == AppConstants.RoleTypes.OrganisationCode)
                            .Include(x => x.OrganisationMembership)
                            .Include(x => x.Role).ThenInclude(x => x.RoleClaims)
                            .OrderBy(x => x.OrganisationMembership!.CreatedAt)
                            .ThenBy(x => x.OrganisationMembershipId)
                            .FirstOrDefaultAsync();

                        if (organisationRole is null)
                        {
                            return null;
                        }

                        // Retrieve previously selected organisation memberships.
                        List<OrganisationMembership> currentMemberships = await _membershipRepo.GetQueryable(x => x.UserId == user.Id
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
                        OrganisationMembership selectedMembership = await _membershipRepo.GetQueryable(x => x.Id == organisationRole.OrganisationMembershipId
                            && x.UserId == user.Id, tracking: true).SingleAsync();

                        selectedMembership.IsCurrent = true;

                        await _membershipRepo.UpdateAsync(selectedMembership);
                    }

                    await transaction.CommitAsync();

                    return organisationRole;
                });
            }

            if (userRole is null)
            {
                await audits.RecordAuthenticationEvent("LoginFailed", AppConstants.AuditOutcomes.DeniedCode, "No active role is assigned to this user.", user);
                return Result<LoggedInUserResponse>.Forbidden("No active role is assigned to this user.");
            }

            // Generate the authentication response for the user.
            Result<LoggedInUserResponse> response = await GenerateUserSession(user, userRole);

            if (!response.IsSuccess)
            {
                return response;
            }

            // Create the refresh token for the authenticated user.
            Result<RefreshTokenResponse> refresh = await _serviceFactory.GetService<IRefreshTokenService>().CreateRefreshToken(new RefreshTokenContext { UserId = user.Id });
            if (!refresh.IsSuccess)
            {
                return Result<LoggedInUserResponse>.FromFailure(refresh);
            }

            await audits.RecordAuthenticationEvent("LoginSucceeded", AppConstants.AuditOutcomes.SuccessCode, "Login succeeded.", user);

            return response;
        }

        public async Task<Result<LoggedInUserResponse>> GenerateUserSession(ApplicationUser user, ApplicationUserRole userRole)
        {
            string? roleName = userRole.Role.Name;
            if (string.IsNullOrWhiteSpace(roleName) || string.IsNullOrWhiteSpace(user.Email))
            {
                return Result<LoggedInUserResponse>.Forbidden("An account email and an active named role are required.");
            }

            string? organisationId = userRole.OrganisationMembership?.OrganisationId;
            string? organisationMembershipId = userRole.OrganisationMembershipId;
                        
            List<ClaimMenuResponse> roleClaims = userRole.Role.RoleClaims.Where(x => x.Active && x.ClaimValue != null)
                .Select(x => new ClaimMenuResponse
                {
                    Claim = x.ClaimValue!,
                    MenuId = x.MenuId
                }).ToList();
                        
            List<ClaimMenuResponse> userClaims = await _unitOfWork.GetRepository<ApplicationUserClaim>().GetQueryable(x => x.UserId == user.Id
                && x.OrganisationMembershipId == organisationMembershipId && x.Active && x.ClaimValue != null)
                .Select(x => new ClaimMenuResponse
                {
                    Claim = x.ClaimValue!,
                    MenuId = x.MenuId
                }).ToListAsync();

            userClaims.AddRange(roleClaims);

            // Retrieve applicable blacklisted claims.
            List<string> blacklistedClaims = await _userClaimBlacklistRepo.GetQueryable(x => (x.UserId == user.Id
                && x.OrganisationId == null && x.RoleId == null)
                || (organisationId != null && x.OrganisationId == organisationId
                    && ((x.UserId == user.Id && x.RoleId == null)
                        || (x.UserId == null && x.RoleId == userRole.RoleId)
                        || (x.UserId == null && x.RoleId == null))))
                .Select(x => x.Claim).Distinct().ToListAsync();

            // Remove blacklisted claims.
            userClaims = userClaims.Where(x => !blacklistedClaims.Any(claim =>
                claim.Trim().ToLowerInvariant() == x.Claim.Trim().ToLowerInvariant()))
                .DistinctBy(x => new { x.Claim, x.MenuId }).ToList();

            // Retrieve the menu items associated with the effective claims.
            Result<IEnumerable<MenuClaimsResponse>> menus = await _serviceFactory.GetService<IMenuService>().GetMenuItems(userClaims, userRole.Role.RoleTypeId);
            if (!menus.IsSuccess)
            {
                return Result<LoggedInUserResponse>.FromFailure(menus);
            }

            List<MenuClaimsResponse> menuItems = menus.Value?.ToList() ?? [];

            JwtTokenResponse access = await GetTokenAsync(user, roleName, organisationId);

            LoggedInUserResponse response = new()
            {
                JwtToken = new JwtToken
                {
                    Token = access.Token,
                    Issuer = access.Issuer,
                    IssuedAt = access.IssuedAt,
                    Expires = access.Expires
                },
                UserType = user.UserType.Name,
                FullName = $"{user.FirstName} {user.LastName}",
                Email = user.Email,
                Role = roleName,
                RequiresOrganisationSelection = false,
                CurrentOrganisationId = organisationId,
                MenuItems = menuItems
            };

            return Result<LoggedInUserResponse>.Success(response);
        }

        public async Task<Result<string>> VerifyUser(VerifyAccountRequest request)
        {
            string email;
            string confirmationToken;
            string resetToken;
            try
            {
                email = MessageEncoder.DecodeString(request.Email);
                confirmationToken = MessageEncoder.DecodeString(request.EmailConfirmationToken);
                resetToken = MessageEncoder.DecodeString(request.ResetPasswordToken);
            }
            catch (ArgumentException)
            {
                return Result<string>.ValidationError("Invalid account verification data.");
            }

            return await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.ReadCommitted);
                ApplicationUser? user = await _userManager.FindByEmailAsync(email);
                if (user is null)
                {
                    return Result<string>.NotFound("User was not found.");
                }

                bool confirmationIsValid = await _userManager.VerifyUserTokenAsync(user, _userManager.Options.Tokens.EmailConfirmationTokenProvider, "EmailConfirmation", confirmationToken);
                if (!confirmationIsValid)
                {
                    return Result<string>.ValidationError("Invalid email confirmation token.");
                }

                bool resetIsValid = await _userManager.VerifyUserTokenAsync(user, _userManager.Options.Tokens.PasswordResetTokenProvider, "ResetPassword", resetToken);
                if (!resetIsValid)
                {
                    return Result<string>.ValidationError("Invalid password reset token.");
                }

                IdentityResult confirmed = await _userManager.ConfirmEmailAsync(user, confirmationToken);
                if (!confirmed.Succeeded)
                {
                    return Result<string>.ValidationError(string.Join("\n", confirmed.Errors.Select(x => x.Description)));
                }

                IdentityResult reset = await _userManager.ResetPasswordAsync(user, resetToken, request.NewPassword);
                if (!reset.Succeeded)
                {
                    return Result<string>.ValidationError(string.Join("\n", reset.Errors.Select(x => x.Description)));
                }

                await transaction.CommitAsync();
                return Result<string>.Success("Password reset was successful.");
            });
        }

        public async Task<Result<string>> ResetPassword(ResetPasswordRequest request)
        {
            string email;
            string token;
            try
            {
                email = MessageEncoder.DecodeString(request.Email);
                token = MessageEncoder.DecodeString(request.ResetPasswordToken);
            }
            catch (ArgumentException)
            {
                return Result<string>.ValidationError("Invalid password reset data.");
            }

            ApplicationUser? user = await _userManager.FindByEmailAsync(email);
            if (user is null || !await _userManager.VerifyUserTokenAsync(user, _userManager.Options.Tokens.PasswordResetTokenProvider, "ResetPassword", token))
            {
                return Result<string>.ValidationError("Invalid password reset data.");
            }

            IdentityResult result = await _userManager.ResetPasswordAsync(user, token, request.NewPassword);
            return result.Succeeded
                ? Result<string>.Success("Password reset was successful.")
                : Result<string>.ValidationError(string.Join("\n", result.Errors.Select(x => x.Description)));
        }

        public async Task<Result<string>> ChangePassword(string userId, ChangePasswordRequest request)
        {
            ApplicationUser? user = await _userManager.FindByIdAsync(userId);
            if (user is null)
            {
                return Result<string>.NotFound("User was not found.");
            }

            if (!user.Active)
            {
                return Result<string>.Forbidden("Account is inactive.");
            }

            IdentityResult result = await _userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
            return result.Succeeded
                ? Result<string>.Success("Password changed successfully.")
                : Result<string>.ValidationError(string.Join("\n", result.Errors.Select(x => x.Description)));
        }

        public async Task<Result<string>> UpdateRecoveryEmail(string userId, string email)
        {
            ApplicationUser? user = await _userManager.FindByIdAsync(userId);
            if (user is null)
            {
                return Result<string>.NotFound("User was not found.");
            }

            if (!user.Active)
            {
                return Result<string>.Forbidden("Account is inactive.");
            }

            string recoveryEmail = email.Trim();
            if (_userManager.NormalizeEmail(recoveryEmail) == user.NormalizedEmail)
            {
                return Result<string>.ValidationError("Recovery email cannot be the same as your email.");
            }

            user.RecoveryEmail = recoveryEmail;
            IdentityResult result = await _userManager.UpdateAsync(user);
            return result.Succeeded
                ? Result<string>.Success("Recovery email updated successfully.")
                : Result<string>.ValidationError(string.Join("\n", result.Errors.Select(x => x.Description)));
        }

        public async Task<Result<string>> ChangeEmail(string userId, ChangeEmailRequestDto request)
        {
            string newEmail;
            string token;
            try
            {
                newEmail = MessageEncoder.DecodeString(request.NewEmail);
                token = MessageEncoder.DecodeString(request.Token);
            }
            catch (ArgumentException)
            {
                return Result<string>.ValidationError("Invalid change-email data.");
            }

            return await _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.ReadCommitted);
                ApplicationUser? user = await _userManager.FindByIdAsync(userId);
                if (user is null)
                {
                    return Result<string>.NotFound("User was not found.");
                }

                if (!user.Active)
                {
                    return Result<string>.Forbidden("Account is inactive.");
                }

                IdentityResult result = await SaveChangedEmail(user, newEmail, token);
                if (!result.Succeeded)
                {
                    return Result<string>.ValidationError(string.Join("\n", result.Errors.Select(x => x.Description)));
                }

                await transaction.CommitAsync();
                return Result<string>.Success("Email changed successfully.");
            });
        }

        public async Task<Result<string>> UnlockUser(GetUserRequest request)
        {
            if (request is null || !Guid.TryParseExact(request.UserId, "D", out Guid userId))
                return Result<string>.ValidationError("Invalid data sent.");

            string targetUserId = userId.ToString();

            _logger.LogInformation("Unlocking user account {UserId}.", targetUserId);

            ApplicationUser? user = await _userRepo.GetQueryable(x => x.Id == targetUserId, tracking: true).SingleOrDefaultAsync();
            if (user is null)
                return Result<string>.NotFound("User not found.");

            if (!await _userManager.IsLockedOutAsync(user))
                return Result<string>.ValidationError("The user account is not locked.");

            user.LockoutEnd = null;
            user.AccessFailedCount = 0;

            IdentityResult result = await _userManager.UpdateAsync(user);

            if (!result.Succeeded)
            {
                _logger.LogWarning("Failed to unlock user account {UserId}.", targetUserId);
                return Result<string>.ValidationError(result.Errors.First().Description);
            }

            _logger.LogInformation("User account {UserId} unlocked successfully.", targetUserId);
            return Result<string>.Success(user.Id);
        }

        public async Task<Result<UnlockUsersResponse>> UnlockUsers(UnlockUsersRequest request)
        {
            if (request is null || request.UserIds is null || request.UserIds.Count == 0
                || request.UserIds.Any(x => !Guid.TryParseExact(x, "D", out _)))
            {
                return Result<UnlockUsersResponse>.ValidationError("Invalid data sent.");
            }

            _logger.LogInformation("Unlocking {UserCount} user accounts.", request.UserIds.Count);

            try
            {
                return await _unitOfWork.ExecuteWithStrategyAsync(async () =>
                {
                    await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

                    DateTimeOffset now = DateTimeOffset.UtcNow;

                    List<string> userIds = request.UserIds.Select(x => Guid.Parse(x).ToString()).Distinct().ToList();

                    List<ApplicationUser> users = await _userRepo.GetQueryable(x => userIds.Contains(x.Id), tracking: true).ToListAsync();

                    List<ApplicationUser> unlockedUsers = [];
                    List<string> processedUserIds = [];
                    List<SkippedUserResponse> skipped = [];

                    foreach (string requestedUserId in request.UserIds)
                    {
                        string userId = Guid.Parse(requestedUserId).ToString();

                        if (processedUserIds.Contains(userId))
                        {
                            skipped.Add(new SkippedUserResponse
                            {
                                UserId = userId,
                                Reason = "The user ID is repeated in the request."
                            });
                            continue;
                        }

                        processedUserIds.Add(userId);

                        ApplicationUser? user = users.SingleOrDefault(x => x.Id == userId);

                        if (user is null)
                        {
                            skipped.Add(new SkippedUserResponse
                            {
                                UserId = userId,
                                Reason = "The user does not exist."
                            });
                            continue;
                        }

                        if (!user.LockoutEnabled || !user.LockoutEnd.HasValue || user.LockoutEnd.Value < now)
                        {
                            skipped.Add(new SkippedUserResponse
                            {
                                UserId = userId,
                                Reason = "The user account is not locked."
                            });
                            continue;
                        }

                        user.LockoutEnd = null;
                        user.AccessFailedCount = 0;
                        user.ConcurrencyStamp = Guid.NewGuid().ToString();

                        unlockedUsers.Add(user);
                    }

                    if (unlockedUsers.Count > 0)
                    {
                        await _unitOfWork.SaveChangesAsync();
                    }

                    List<UnlockedUserResponse> unlocked = _mapper.Map<List<UnlockedUserResponse>>(unlockedUsers);

                    await transaction.CommitAsync();

                    _logger.LogInformation("Unlocked {UnlockedCount} user accounts and skipped {SkippedCount} user accounts.",
                        unlocked.Count, skipped.Count);

                    return Result<UnlockUsersResponse>.Success(new UnlockUsersResponse
                    {
                        Unlocked = unlocked,
                        Skipped = skipped
                    });
                });
            }
            catch (DbUpdateConcurrencyException)
            {
                _logger.LogWarning("A concurrency conflict occurred while unlocking user accounts.");
                return Result<UnlockUsersResponse>.Conflict("One or more user accounts were modified by another operation. Please try again.");
            }
            catch (SqlException ex) when (ex.Number == 1205)
            {
                _logger.LogWarning(ex, "A database conflict occurred while unlocking user accounts.");
                return Result<UnlockUsersResponse>.Conflict("One or more user accounts were modified by another operation. Please try again.");
            }
            catch (Exception ex) when (ex.ContainsSqlServerError(1205))
            {
                _logger.LogWarning(ex, "A database conflict occurred while unlocking user accounts.");
                return Result<UnlockUsersResponse>.Conflict("One or more user accounts were modified by another operation. Please try again.");
            }
        }

        public async Task<Result<UserResponse>> GetUser(GetUserRequest request)
        {
            if (request is null || !Guid.TryParseExact(request.UserId, "D", out Guid userId))
            {
                return Result<UserResponse>.ValidationError("Invalid data sent.");
            }

            _logger.LogInformation("Retrieving user with ID {UserId}.", request.UserId);

            UserResponse? user = await _userManager.Users.AsNoTracking()
                .Where(x => x.Id == userId.ToString())
                .ProjectTo<UserResponse>(_mapper.ConfigurationProvider)
                .SingleOrDefaultAsync();

            if (user is null)
            {
                _logger.LogWarning("User with ID {UserId} was not found.", request.UserId);
                return Result<UserResponse>.NotFound("User not found.");
            }

            _logger.LogInformation("User with ID {UserId} retrieved successfully.", request.UserId);
            return Result<UserResponse>.Success(user);
        }

        public async Task<Result<string>> ToggleUserStatus(GetUserRequest request)
        {
            if (request is null || !Guid.TryParseExact(request.UserId, "D", out Guid userId))
            {
                return Result<string>.ValidationError("Invalid data sent.");
            }

            string targetUserId = userId.ToString();

            _logger.LogInformation("Toggling user status for user {UserId}.", targetUserId);

            try
            {
                return await _unitOfWork.ExecuteWithStrategyAsync(async () =>
                {
                    await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

                    ApplicationUser? user = await _userRepo.GetQueryable(x => x.Id == targetUserId, tracking: true).Include(x => x.UserType).SingleOrDefaultAsync();
                    if (user is null)
                        return Result<string>.NotFound("User not found.");

                    if (user.Active)
                    {
                        string? currentUserId = _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);

                        if (currentUserId == targetUserId)
                            return Result<string>.ValidationError("You cannot deactivate your own account.");

                        bool isSuperAdmin = await _userRoleRepo.GetQueryable(x => x.UserId == targetUserId
                            && x.OrganisationMembershipId == null && x.Role.Code == AppConstants.Roles.SuperAdminCode)
                            .AnyAsync();

                        if (isSuperAdmin)
                            return Result<string>.ValidationError("A Super Admin account cannot be deactivated.");

                        if (user.UserType.Code == AppConstants.UserTypes.CustomerCode)
                        {
                            List<string> organisationIds = await _userRoleRepo.GetQueryable(x => x.UserId == targetUserId
                                && x.OrganisationMembership != null
                                && x.OrganisationMembership.Active
                                && x.Role.Code == AppConstants.Roles.OwnerCode)
                                .Select(x => x.OrganisationMembership!.OrganisationId)
                                .Distinct().ToListAsync();

                            if (organisationIds.Count > 0)
                            {
                                List<string> organisationsWithOtherOwners = await _userRoleRepo.GetQueryable(x =>
                                    x.UserId != targetUserId
                                    && x.OrganisationMembership != null
                                    && organisationIds.Contains(x.OrganisationMembership.OrganisationId)
                                    && x.OrganisationMembership.Active
                                    && x.User.Active
                                    && x.Active
                                    && x.Role.Active
                                    && x.Role.Code == AppConstants.Roles.OwnerCode
                                    && x.Role.RoleType.Active
                                    && x.Role.RoleType.Code == AppConstants.RoleTypes.OrganisationCode)
                                    .Select(x => x.OrganisationMembership!.OrganisationId)
                                    .Distinct().ToListAsync();

                                if (organisationIds.Any(x => !organisationsWithOtherOwners.Contains(x)))
                                {
                                    return Result<string>.Conflict("The user is the only eligible active Owner of one or more organisations.");
                                }
                            }
                        }
                    }

                    user.Active = !user.Active;
                    user.ConcurrencyStamp = Guid.NewGuid().ToString();

                    await _unitOfWork.SaveChangesAsync();
                    await transaction.CommitAsync();

                    _logger.LogInformation("User {UserId} status updated to {Active}.", targetUserId, user.Active);

                    return Result<string>.Success(user.Id);
                });
            }
            catch (DbUpdateConcurrencyException)
            {
                _logger.LogWarning("A concurrency conflict occurred while updating user {UserId}.", targetUserId);
                return Result<string>.Conflict("The user account was modified by another operation. Please try again.");
            }
            catch (Exception ex) when (ex.ContainsSqlServerError(1205))
            {
                _logger.LogWarning(ex, "A database conflict occurred while updating user {UserId}.", targetUserId);
                return Result<string>.Conflict("The user account was modified by another operation. Please try again.");
            }
        }

        public async Task<Result<ToggleUsersStatusResponse>> ToggleUsersStatus(ToggleUsersStatusRequest request)
        {
            if (request is null || request.UserIds is null || request.UserIds.Count == 0
                || request.UserIds.Any(x => !Guid.TryParseExact(x, "D", out _)))
            {
                return Result<ToggleUsersStatusResponse>.ValidationError("Invalid data sent.");
            }

            _logger.LogInformation("Toggling user status for {UserCount} users.", request.UserIds.Count);

            string? currentUserId = _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);

            try
            {
                return await _unitOfWork.ExecuteWithStrategyAsync(async () =>
                {
                    await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

                    List<string> userIds = request.UserIds.Select(x => Guid.Parse(x).ToString()).Distinct().ToList();

                    List<ApplicationUser> users = await _userRepo.GetQueryable(x => userIds.Contains(x.Id), tracking: true)
                        .Include(x => x.UserType).ToListAsync();

                    List<string> superAdminIds = await _userRoleRepo.GetQueryable(x => userIds.Contains(x.UserId)
                        && x.OrganisationMembershipId == null
                        && x.Role.Code == AppConstants.Roles.SuperAdminCode)
                        .Select(x => x.UserId).Distinct().ToListAsync();

                    List<string> activeCustomerIds = users.Where(x => x.Active
                        && x.UserType.Code == AppConstants.UserTypes.CustomerCode)
                        .Select(x => x.Id).ToList();

                    List<ApplicationUserRole> customerOwnerRoles = await _userRoleRepo.GetQueryable(x =>
                        activeCustomerIds.Contains(x.UserId)
                        && x.OrganisationMembership != null
                        && x.OrganisationMembership.Active
                        && x.Role.Code == AppConstants.Roles.OwnerCode)
                        .Include(x => x.OrganisationMembership).ToListAsync();

                    List<string> organisationIds = customerOwnerRoles
                        .Select(x => x.OrganisationMembership!.OrganisationId)
                        .Distinct().ToList();

                    List<ApplicationUserRole> eligibleOwnerRoles = await _userRoleRepo.GetQueryable(x =>
                        x.OrganisationMembership != null
                        && organisationIds.Contains(x.OrganisationMembership.OrganisationId)
                        && x.OrganisationMembership.Active
                        && x.User.Active
                        && x.Active
                        && x.Role.Active
                        && x.Role.Code == AppConstants.Roles.OwnerCode
                        && x.Role.RoleType.Active
                        && x.Role.RoleType.Code == AppConstants.RoleTypes.OrganisationCode)
                        .Include(x => x.OrganisationMembership).ToListAsync();

                    List<ApplicationUser> usersToToggle = [];
                    List<string> deactivatedUserIds = [];
                    List<string> processedUserIds = [];
                    List<SkippedUserResponse> skipped = [];

                    foreach (string requestedUserId in request.UserIds)
                    {
                        string userId = Guid.Parse(requestedUserId).ToString();

                        if (processedUserIds.Contains(userId))
                        {
                            skipped.Add(new SkippedUserResponse
                            {
                                UserId = userId,
                                Reason = "The user ID is repeated in the request."
                            });
                            continue;
                        }

                        processedUserIds.Add(userId);

                        ApplicationUser? user = users.SingleOrDefault(x => x.Id == userId);

                        if (user is null)
                        {
                            skipped.Add(new SkippedUserResponse
                            {
                                UserId = userId,
                                Reason = "The user does not exist."
                            });
                            continue;
                        }

                        if (user.Active)
                        {
                            if (currentUserId == userId)
                            {
                                skipped.Add(new SkippedUserResponse
                                {
                                    UserId = userId,
                                    Reason = "You cannot deactivate your own account."
                                });
                                continue;
                            }

                            if (superAdminIds.Contains(userId))
                            {
                                skipped.Add(new SkippedUserResponse
                                {
                                    UserId = userId,
                                    Reason = "A Super Admin account cannot be deactivated."
                                });
                                continue;
                            }

                            if (user.UserType.Code == AppConstants.UserTypes.CustomerCode)
                            {
                                List<string> userOrganisationIds = customerOwnerRoles
                                    .Where(x => x.UserId == userId)
                                    .Select(x => x.OrganisationMembership!.OrganisationId)
                                    .Distinct().ToList();

                                if (userOrganisationIds.Count > 0)
                                {
                                    List<string> organisationsWithOtherOwners = eligibleOwnerRoles
                                        .Where(x => x.UserId != userId
                                            && !deactivatedUserIds.Contains(x.UserId)
                                            && userOrganisationIds.Contains(x.OrganisationMembership!.OrganisationId))
                                        .Select(x => x.OrganisationMembership!.OrganisationId)
                                        .Distinct().ToList();

                                    if (userOrganisationIds.Any(x => !organisationsWithOtherOwners.Contains(x)))
                                    {
                                        skipped.Add(new SkippedUserResponse
                                        {
                                            UserId = userId,
                                            Reason = "The user is the only eligible active Owner of one or more organisations."
                                        });
                                        continue;
                                    }
                                }
                            }

                            deactivatedUserIds.Add(userId);
                        }

                        user.Active = !user.Active;
                        user.ConcurrencyStamp = Guid.NewGuid().ToString();

                        usersToToggle.Add(user);
                    }

                    if (usersToToggle.Count > 0)
                    {
                        await _unitOfWork.SaveChangesAsync();
                    }

                    List<ToggledUserResponse> toggled = _mapper.Map<List<ToggledUserResponse>>(usersToToggle);

                    await transaction.CommitAsync();

                    _logger.LogInformation("Toggled {ToggledCount} users and skipped {SkippedCount} users.",
                        toggled.Count, skipped.Count);

                    return Result<ToggleUsersStatusResponse>.Success(new ToggleUsersStatusResponse
                    {
                        Toggled = toggled,
                        Skipped = skipped
                    });
                });
            }
            catch (DbUpdateConcurrencyException)
            {
                _logger.LogWarning("A concurrency conflict occurred while toggling user accounts.");
                return Result<ToggleUsersStatusResponse>.Conflict("One or more user accounts were modified by another operation. Please try again.");
            }
            catch (Exception ex) when (ex.ContainsSqlServerError(1205))
            {
                _logger.LogWarning(ex, "A database conflict occurred while toggling user accounts.");
                return Result<ToggleUsersStatusResponse>.Conflict("One or more user accounts were modified by another operation. Please try again.");
            }
        }

        public Task<int> DeleteUnconfirmedUsers(int retentionDays)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(retentionDays);

            DateTime cutoff = DateTime.UtcNow.AddDays(-retentionDays);
            return _unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
                IRepository<ApplicationUser> users = _unitOfWork.GetRepository<ApplicationUser>();
                IQueryable<IdempotencyRecord> records = _unitOfWork.GetRepository<IdempotencyRecord>().GetQueryable();
                int deleted = await users.DeleteRangeAsync(x => !x.EmailConfirmed && x.CreatedAt <= cutoff && x.Staff == null && x.Customer == null
                    && !x.OrganisationMemberships.Any() && !x.UserRoles.Any() && !x.RefreshTokens.Any() && !records.Any(record => record.UserId == x.Id));
                await transaction.CommitAsync();
                _logger.LogInformation("Removed {DeletedCount} expired unconfirmed accounts.", deleted);
                return deleted;
            });
        }

        public async Task<Result<PagedResponse<UserResponse>>> GetUsers(GetUsersRequest request)
        {
            if (request is null)
            {
                return Result<PagedResponse<UserResponse>>.ValidationError("Invalid data sent.");
            }

            _logger.LogInformation("Retrieving users.");

            IQueryable<ApplicationUser> query = _userManager.Users.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(request.SearchTerm))
            {
                string searchTerm = request.SearchTerm.Trim();
                query = query.Where(x => x.FirstName.Contains(searchTerm)
                    || x.LastName.Contains(searchTerm)
                    || (x.Email != null && x.Email.Contains(searchTerm))
                    || (x.UserName != null && x.UserName.Contains(searchTerm))
                    || (x.PhoneNumber != null && x.PhoneNumber.Contains(searchTerm)));
            }

            if (request.UserTypeId.HasValue)
            {
                query = query.Where(x => x.UserTypeId == request.UserTypeId.Value);
            }

            if (request.GenderId.HasValue)
            {
                query = query.Where(x => x.GenderId == request.GenderId.Value);
            }

            if (request.Active.HasValue)
            {
                query = query.Where(x => x.Active == request.Active.Value);
            }

            if (request.EmailConfirmed.HasValue)
            {
                query = query.Where(x => x.EmailConfirmed == request.EmailConfirmed.Value);
            }

            if (!string.IsNullOrWhiteSpace(request.RoleId)
                || request.RoleTypeId.HasValue
                || !string.IsNullOrWhiteSpace(request.OrganisationId))
            {
                query = query.Where(x => x.UserRoles.Any(r =>
                    (string.IsNullOrWhiteSpace(request.RoleId) || r.RoleId == request.RoleId)
                    && (!request.RoleTypeId.HasValue || r.Role.RoleTypeId == request.RoleTypeId.Value)
                    && (string.IsNullOrWhiteSpace(request.OrganisationId)
                        || (r.OrganisationMembership != null
                            && r.OrganisationMembership.OrganisationId == request.OrganisationId
                            && r.OrganisationMembership.Active))));
            }

            if (!string.IsNullOrWhiteSpace(request.StartDate))
            {
                DateTime startDate = DateTime.ParseExact(request.StartDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                query = query.Where(x => x.CreatedAt >= startDate);
            }

            if (!string.IsNullOrWhiteSpace(request.EndDate))
            {
                DateTime endDate = DateTime.ParseExact(request.EndDate, "yyyy-MM-dd", CultureInfo.InvariantCulture)
                    .Date.AddTicks(TimeSpan.TicksPerDay - 1);

                query = query.Where(x => x.CreatedAt <= endDate);
            }

            PagedList<UserResponse> users = await query.ProjectTo<UserResponse>(_mapper.ConfigurationProvider)
                .GetPagedItems(request, x => x.UserId, x => x.OrderBy(u => u.LastName).ThenBy(u => u.FirstName));

            PagedResponse<UserResponse> response = new()
            {
                MetaData = users.MetaData,
                Items = users
            };

            _logger.LogInformation("Retrieved {UserCount} users.", users.Count);

            return Result<PagedResponse<UserResponse>>.Success(response);
        }

        public async Task<Result<UserStatisticsResponse>> GetUserStatistics()
        {
            _logger.LogInformation("Retrieving user statistics.");

            DateTime today = DateTime.UtcNow.Date;
            DateTime monthStart = new(today.Year, today.Month, 1);
            DateTime yearStart = new(today.Year, 1, 1);

            DateTime tomorrow = today.AddDays(1);
            DateTime nextMonth = monthStart.AddMonths(1);
            DateTime nextYear = yearStart.AddYears(1);

            UserStatisticsResponse? statistics = await _userManager.Users
                .AsNoTracking()
                .GroupBy(x => 1)
                .Select(x => new UserStatisticsResponse
                {
                    TotalUsers = x.LongCount(),
                    ActiveUsers = x.LongCount(u => u.Active),
                    InactiveUsers = x.LongCount(u => !u.Active),

                    TotalStaff = x.LongCount(u => u.UserType.Code == AppConstants.UserTypes.StaffCode),
                    TotalCustomers = x.LongCount(u => u.UserType.Code == AppConstants.UserTypes.CustomerCode),

                    ActiveStaff = x.LongCount(u => u.UserType.Code == AppConstants.UserTypes.StaffCode && u.Active),
                    InactiveStaff = x.LongCount(u => u.UserType.Code == AppConstants.UserTypes.StaffCode && !u.Active),

                    ActiveCustomers = x.LongCount(u => u.UserType.Code == AppConstants.UserTypes.CustomerCode && u.Active),
                    InactiveCustomers = x.LongCount(u => u.UserType.Code == AppConstants.UserTypes.CustomerCode && !u.Active),

                    ConfirmedUsers = x.LongCount(u => u.EmailConfirmed),
                    UnconfirmedUsers = x.LongCount(u => !u.EmailConfirmed),

                    UsersRegisteredToday = x.LongCount(u => u.CreatedAt >= today && u.CreatedAt < tomorrow),
                    UsersRegisteredThisMonth = x.LongCount(u => u.CreatedAt >= monthStart && u.CreatedAt < nextMonth),
                    UsersRegisteredThisYear = x.LongCount(u => u.CreatedAt >= yearStart && u.CreatedAt < nextYear)
                }).SingleOrDefaultAsync();

            statistics ??= new UserStatisticsResponse();

            _logger.LogInformation("User statistics retrieved successfully.");
            return Result<UserStatisticsResponse>.Success(statistics);
        }

        private async Task<IdentityResult> SaveChangedEmail(ApplicationUser user, string newEmail, string token)
        {
            IdentityResult changed = await _userManager.ChangeEmailAsync(user, newEmail, token);
            return changed.Succeeded ? await _userManager.SetUserNameAsync(user, newEmail) : changed;
        }

        private Task<JwtTokenResponse> GetTokenAsync(ApplicationUser user, string role, string? organisationId = null)
        {
            List<Claim> additionalClaims = [];

            if (!string.IsNullOrWhiteSpace(organisationId))
            {
                additionalClaims.Add(new Claim("organisation_id", organisationId));
            }

            return _serviceFactory.GetService<IJwtAuthenticator>().GenerateJwtToken(user, role, additionalClaims: additionalClaims);
        }
    }
}