using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Results;

namespace Shared.Application.Interfaces;

public interface IRefreshTokenService
{
    Task<Result<RefreshTokenResponse>> CreateRefreshToken(RefreshTokenContext request);
    Task<Result<RefreshToken>> ValidateRefreshToken(string refreshToken);
    Task<Result<RefreshTokenResponse>> RotateRefreshToken(RefreshTokenRotationRequest request);
    Task<Result<JwtTokenResponse>> RefreshAccessToken();
    Task<Result<string>> RevokeCurrentRefreshToken();
    Task<Result<string>> RevokeAllCurrentUserTokens();
    Task<Result<string>> RevokeRefreshToken(RefreshTokenRevocationRequest request);
    Task<Result<string>> RevokeTokenFamily(string familyId, TokenRevocationContext request);
    Task<Result<string>> RevokeAllUserTokens(string userId, TokenRevocationContext request);
}