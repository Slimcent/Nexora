using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nexora.Data.Interfaces;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Results;
using Shared.Application.Interfaces;
using System.Data;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace Shared.Application.Services;

public class RefreshTokenService(IServiceFactory serviceFactory) : IRefreshTokenService
{
    private const string CookieName = "refreshToken";
    private const int RefreshTokenLifetimeDays = 30;
    private const int RefreshTokenFamilyLifetimeDays = 90;
    private readonly IUnitOfWork _unitOfWork = serviceFactory.GetService<IUnitOfWork>();
    private readonly IHttpContextAccessor _contextAccessor = serviceFactory.GetService<IHttpContextAccessor>();
    private readonly ILogger<RefreshTokenService> _logger = serviceFactory.GetService<ILogger<RefreshTokenService>>();
    private readonly TimeProvider _clock = serviceFactory.GetService<TimeProvider>();

    public async Task<Result<RefreshTokenResponse>> CreateRefreshToken(RefreshTokenContext request)
    {
        string userId = request.UserId;
        DateTimeOffset now = _clock.GetUtcNow();
        string value = GenerateToken();
        RefreshToken token = new()
        {
            UserId = userId,
            TokenFamilyId = Guid.NewGuid().ToString(),
            TokenHash = HashToken(value),
            CreatedAt = now,
            ExpiresAt = now.AddDays(RefreshTokenLifetimeDays)
        };

        await _unitOfWork.ExecuteWithStrategyAsync(async () =>
        {
            await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
            await AcquireTokenWriteLock(userId);
            await _unitOfWork.GetRepository<RefreshToken>().AddAsync(token);
            await transaction.CommitAsync();
            return true;
        });
        SetRefreshTokenCookie(value, token.ExpiresAt);
        _logger.LogInformation("Created refresh session for user {UserId}.", userId);
        return Result<RefreshTokenResponse>.Created(new RefreshTokenResponse { RefreshToken = value, ExpiresAt = token.ExpiresAt });
    }

    public async Task<Result<JwtTokenResponse>> RefreshAccessToken()
    {
        Result<(RefreshTokenResponse Refresh, JwtTokenResponse? Access)> result = await Rotate(GetRefreshTokenCookie(), issueAccessToken: true);
        return result.IsSuccess ? Result<JwtTokenResponse>.Success(result.Value.Access!) : Result<JwtTokenResponse>.FromFailure(result);
    }

    public async Task<Result<RefreshTokenResponse>> RotateRefreshToken(RefreshTokenRotationRequest request)
    {
        Result<(RefreshTokenResponse Refresh, JwtTokenResponse? Access)> result = await Rotate(request.RefreshToken, issueAccessToken: false);
        return result.IsSuccess ? Result<RefreshTokenResponse>.Success(result.Value.Refresh) : Result<RefreshTokenResponse>.FromFailure(result);
    }

    private async Task<Result<(RefreshTokenResponse Refresh, JwtTokenResponse? Access)>> Rotate(string? value, bool issueAccessToken)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Result<(RefreshTokenResponse Refresh, JwtTokenResponse? Access)>.Unauthorized("Invalid refresh token.");
        }

        IRepository<RefreshToken> tokens = _unitOfWork.GetRepository<RefreshToken>();
        byte[] hash = HashToken(value);
        string? userId = await tokens.GetQueryable(x => x.TokenHash == hash).Select(x => x.UserId).SingleOrDefaultAsync();

        if (userId is null)
        {
            DeleteRefreshTokenCookie();
            return Result<(RefreshTokenResponse Refresh, JwtTokenResponse? Access)>.Unauthorized("Invalid refresh token.");
        }

        string replacementValue = GenerateToken();
        DateTimeOffset replacementExpiry = default;

        Result<(RefreshTokenResponse Refresh, JwtTokenResponse? Access)> result = await _unitOfWork.ExecuteWithStrategyAsync(async () =>
        {
            await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);

            await AcquireTokenWriteLock(userId);

            RefreshToken? existing = await tokens.GetSingleByAsync(x => x.TokenHash == hash, tracking: true);
            DateTimeOffset now = _clock.GetUtcNow();

            if (existing is null)
            {
                return Result<(RefreshTokenResponse Refresh, JwtTokenResponse? Access)>.Unauthorized("Invalid refresh token.");
            }

            if (existing.ReplacedByTokenId is not null)
            {
                await tokens.UpdateRangeAsync(x => x.UserId == existing.UserId && x.TokenFamilyId == existing.TokenFamilyId && x.RevokedAt == null, x =>
                {
                    x.RevokedAt = now;
                    x.RevocationReason = "Refresh token reuse detected.";
                });

                await transaction.CommitAsync();

                return Result<(RefreshTokenResponse Refresh, JwtTokenResponse? Access)>.Unauthorized("Refresh token has already been used.");
            }

            if (existing.RevokedAt.HasValue || existing.ExpiresAt <= now)
            {
                return Result<(RefreshTokenResponse Refresh, JwtTokenResponse? Access)>.Unauthorized("Invalid refresh token.");
            }

            UserManager<ApplicationUser> users = serviceFactory.GetService<UserManager<ApplicationUser>>();

            ApplicationUser? user = await _unitOfWork.GetRepository<ApplicationUser>().GetQueryable(x => x.Id == existing.UserId)
                .Include(x => x.UserType)
                .SingleOrDefaultAsync();

            if (user is not null && !user.Active)
            {
                await tokens.UpdateRangeAsync(x => x.UserId == user.Id && x.RevokedAt == null, x =>
                {
                    x.RevokedAt = now;
                    x.RevocationReason = "User account is inactive.";
                });

                await transaction.CommitAsync();

                return Result<(RefreshTokenResponse Refresh, JwtTokenResponse? Access)>.Forbidden("Account is inactive.");
            }

            if (user is null || await users.IsLockedOutAsync(user))
            {
                return Result<(RefreshTokenResponse Refresh, JwtTokenResponse? Access)>.Unauthorized("Invalid refresh token.");
            }

            if (user.UserType is not { Active: true })
            {
                return Result<(RefreshTokenResponse Refresh, JwtTokenResponse? Access)>.Forbidden("User type is inactive.");
            }

            DateTimeOffset familyCreatedAt = await tokens.GetQueryable(x => x.UserId == existing.UserId && x.TokenFamilyId == existing.TokenFamilyId)
                .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).Select(x => x.CreatedAt).FirstAsync();

            DateTimeOffset familyExpiresAt = familyCreatedAt.AddDays(RefreshTokenFamilyLifetimeDays);

            if (familyExpiresAt <= now)
            {
                return Result<(RefreshTokenResponse Refresh, JwtTokenResponse? Access)>.Unauthorized("Refresh token session has expired.");
            }

            replacementExpiry = now.AddDays(RefreshTokenLifetimeDays);

            if (replacementExpiry > familyExpiresAt)
            {
                replacementExpiry = familyExpiresAt;
            }

            bool isStaff = user.UserType.Code == AppConstants.UserTypes.StaffCode;
            bool isCustomer = user.UserType.Code == AppConstants.UserTypes.CustomerCode;

            if (!isStaff && !isCustomer)
            {
                return Result<(RefreshTokenResponse Refresh, JwtTokenResponse? Access)>.Forbidden("Invalid user type.");
            }

            IRepository<ApplicationUserRole> userRoles = _unitOfWork.GetRepository<ApplicationUserRole>();

            ApplicationUserRole? userRole = null;

            string? organisationId = null;

            // Retrieve the platform role assigned to the staff.
            if (isStaff)
            {
                userRole = await userRoles.GetQueryable(x => x.UserId == user.Id && x.OrganisationMembershipId == null && x.Active
                    && x.Role.Active && x.Role.RoleType.Active
                    && x.Role.RoleType.Code == AppConstants.RoleTypes.PlatformCode)
                    .Include(x => x.Role)
                    .SingleOrDefaultAsync();
            }

            // Retrieve the role assigned to the customer's current organisation.
            if (isCustomer)
            {
                userRole = await userRoles.GetQueryable(x => x.UserId == user.Id
                    && x.OrganisationMembershipId != null && x.Active
                    && x.OrganisationMembership!.Active
                    && x.OrganisationMembership.Organisation.Active
                    && x.OrganisationMembership.IsCurrent
                    && x.Role.Active && x.Role.RoleType.Active
                    && x.Role.RoleType.Code == AppConstants.RoleTypes.OrganisationCode)
                    .Include(x => x.OrganisationMembership)
                    .Include(x => x.Role)
                    .SingleOrDefaultAsync();

                organisationId = userRole?.OrganisationMembership?.OrganisationId;
            }

            string? roleName = userRole?.Role.Name;
            if (string.IsNullOrWhiteSpace(roleName))
            {
                return Result<(RefreshTokenResponse Refresh, JwtTokenResponse? Access)>.Forbidden("No active role is assigned to this user.");
            }

            // Include the current organisation in the access token.
            List<Claim> additionalClaims = [];

            if (!string.IsNullOrWhiteSpace(organisationId))
            {
                additionalClaims.Add(new Claim("organisation_id", organisationId));
            }

            JwtTokenResponse? access = issueAccessToken
                ? await serviceFactory.GetService<IJwtAuthenticator>().GenerateJwtToken(user, roleName, additionalClaims: additionalClaims)
                : null;

            RefreshToken replacement = new()
            {
                UserId = user.Id,
                TokenFamilyId = existing.TokenFamilyId,
                TokenHash = HashToken(replacementValue),
                CreatedAt = now,
                ExpiresAt = replacementExpiry
            };

            await tokens.AddAsync(replacement);

            existing.RevokedAt = now;
            existing.ReplacedByTokenId = replacement.Id;
            existing.RevocationReason = "Replaced by a new refresh token.";

            await tokens.UpdateAsync(existing);
            await transaction.CommitAsync();

            return Result<(RefreshTokenResponse Refresh, JwtTokenResponse? Access)>.Success((new RefreshTokenResponse
            {
                RefreshToken = replacementValue,
                ExpiresAt = replacementExpiry
            }, access));
        });

        if (result.IsSuccess)
        {
            SetRefreshTokenCookie(replacementValue, replacementExpiry);
            _logger.LogInformation("Rotated refresh session for user {UserId}.", userId);
        }
        else
        {
            DeleteRefreshTokenCookie();
        }

        return result;
    }

    public async Task<Result<string>> RevokeCurrentRefreshToken()
    {
        string? userId = serviceFactory.GetService<ICurrentUser>().UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result<string>.Unauthorized("The authenticated user could not be identified.");
        }

        string? value = GetRefreshTokenCookie();
        if (!string.IsNullOrWhiteSpace(value))
        {
            byte[] hash = HashToken(value);
            await RevokeTokens(userId, hash, "User logged out.");
        }

        DeleteRefreshTokenCookie();
        return Result<string>.Success("Logged out.");
    }

    public async Task<Result<string>> RevokeAllCurrentUserTokens()
    {
        string? userId = serviceFactory.GetService<ICurrentUser>().UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result<string>.Unauthorized("The authenticated user could not be identified.");
        }

        await RevokeTokens(userId, null, "User logged out of all sessions.");

        DeleteRefreshTokenCookie();
        return Result<string>.Success("Logged out of all sessions.");
    }

    public async Task<Result<RefreshToken>> ValidateRefreshToken(string refreshToken)
    {
        RefreshToken? token = await FindToken(refreshToken);
        if (token is null)
        {
            return Result<RefreshToken>.Unauthorized("Invalid refresh token.");
        }

        return await _unitOfWork.ExecuteWithStrategyAsync(async () =>
        {
            await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
            await AcquireTokenWriteLock(token.UserId);
            IRepository<RefreshToken> tokens = _unitOfWork.GetRepository<RefreshToken>();
            RefreshToken? current = await tokens.GetSingleByAsync(x => x.Id == token.Id);
            if (current is null)
            {
                return Result<RefreshToken>.Unauthorized("Invalid refresh token.");
            }

            DateTimeOffset now = _clock.GetUtcNow();
            if (current.ReplacedByTokenId is not null)
            {
                await tokens.UpdateRangeAsync(x => x.UserId == current.UserId && x.TokenFamilyId == current.TokenFamilyId && x.RevokedAt == null, x =>
                {
                    x.RevokedAt = now;
                    x.RevocationReason = "Refresh token reuse detected.";
                });
                await transaction.CommitAsync();
                return Result<RefreshToken>.Unauthorized("Refresh token has already been used.");
            }

            if (current.RevokedAt.HasValue)
            {
                return Result<RefreshToken>.Unauthorized("Refresh token has been revoked.");
            }

            DateTimeOffset familyCreatedAt = await tokens.GetQueryable(x => x.UserId == current.UserId && x.TokenFamilyId == current.TokenFamilyId)
                .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).Select(x => x.CreatedAt).FirstAsync();
            if (familyCreatedAt.AddDays(RefreshTokenFamilyLifetimeDays) <= now)
            {
                return Result<RefreshToken>.Unauthorized("Refresh token session has expired.");
            }

            return current.ExpiresAt <= now
                ? Result<RefreshToken>.Unauthorized("Refresh token has expired.")
                : Result<RefreshToken>.Success(current);
        });
    }

    public async Task<Result<string>> RevokeRefreshToken(RefreshTokenRevocationRequest request)
    {
        RefreshToken? token = await FindToken(request.RefreshToken);
        if (token is null)
        {
            return Result<string>.Unauthorized("Invalid refresh token.");
        }

        int count = await RevokeTokens(token.UserId, token.TokenHash, request.Reason);
        return Result<string>.Success(count == 0 ? "Refresh token has already been revoked." : "Refresh token revoked successfully.");
    }

    public async Task<Result<string>> RevokeTokenFamily(string familyId, TokenRevocationContext request)
    {
        List<string> userIds = await _unitOfWork.GetRepository<RefreshToken>().GetQueryable(x => x.TokenFamilyId == familyId && x.RevokedAt == null)
            .Select(x => x.UserId).Distinct().OrderBy(x => x).ToListAsync();
        int count = 0;
        foreach (string userId in userIds)
        {
            count += await RevokeTokens(userId, null, request.Reason, familyId);
        }

        return Result<string>.Success(count == 0 ? "Token family already revoked." : "Token family revoked successfully.");
    }

    public async Task<Result<string>> RevokeAllUserTokens(string userId, TokenRevocationContext request)
    {
        int count = await RevokeTokens(userId, null, request.Reason);
        return Result<string>.Success(count == 0 ? "No active refresh tokens found." : "All refresh tokens revoked successfully.");
    }

    private Task<RefreshToken?> FindToken(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Task.FromResult<RefreshToken?>(null);
        }

        byte[] hash = HashToken(value);
        return _unitOfWork.GetRepository<RefreshToken>().GetSingleByAsync(x => x.TokenHash == hash);
    }

    private Task<int> RevokeTokens(string userId, byte[]? tokenHash, string reason, string? familyId = null)
    {
        return _unitOfWork.ExecuteWithStrategyAsync(async () =>
        {
            await using IUnitOfWorkTransaction transaction = await _unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
            await AcquireTokenWriteLock(userId);
            DateTimeOffset now = _clock.GetUtcNow();
            int revoked = await _unitOfWork.GetRepository<RefreshToken>()
                .UpdateRangeAsync(x => x.UserId == userId && x.RevokedAt == null && (tokenHash == null || x.TokenHash == tokenHash) && (familyId == null || x.TokenFamilyId == familyId), x =>
                {
                    x.RevokedAt = now;
                    x.RevokedByUserId = userId;
                    x.RevocationReason = reason;
                });

            await transaction.CommitAsync();
            _logger.LogInformation("Revoked {TokenCount} refresh tokens for user {UserId}.", revoked, userId);
            return revoked;
        });
    }

    private Task AcquireTokenWriteLock(string userId)
    {
        return _unitOfWork.UsesSqlServer
            ? _unitOfWork.AcquireRefreshTokenWriteLockAsync(userId, _contextAccessor.HttpContext?.RequestAborted ?? CancellationToken.None)
            : Task.CompletedTask;
    }

    private static string GenerateToken() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(64));

    private string? GetRefreshTokenCookie() => _contextAccessor.HttpContext?.Request.Cookies[CookieName];

    private static byte[] HashToken(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    private void SetRefreshTokenCookie(string value, DateTimeOffset expiresAt)
    {
        _contextAccessor.HttpContext?.Response.Cookies.Append(CookieName, value, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            IsEssential = true,
            Expires = expiresAt
        });
    }

    private void DeleteRefreshTokenCookie()
    {
        _contextAccessor.HttpContext?.Response.Cookies.Delete(CookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            IsEssential = true
        });
    }
}