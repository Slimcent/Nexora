using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nexora.Api.Extensions;
using Nexora.Api.Documentation.Attributes;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Results;
using Shared.Application.Interfaces;

namespace Nexora.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(IUserService userService, IEmailService emailService, IRefreshTokenService refreshTokens) : BaseController
{
    [AllowAnonymous]
    [HttpPost("login", Name = "login")]
    [ApiDocumentation("login")]
    public async Task<IActionResult> UserLogin([FromBody] LoginRequest request)
    {
        Result<LoggedInUserResponse> result = await userService.UserLogin(request);
        return result.ToActionResult(HttpContext);
    }

    [AllowAnonymous]
    [HttpPost("refresh-token", Name = "refresh-token")]
    [ApiDocumentation("refresh-token")]
    public async Task<IActionResult> RefreshToken()
    {
        Result<JwtTokenResponse> result = await refreshTokens.RefreshAccessToken();
        return result.ToActionResult(HttpContext);
    }

    [Authorize]
    [HttpPost("logout", Name = "logout")]
    [ApiDocumentation("logout")]
    public async Task<IActionResult> Logout()
    {
        Result<string> result = await refreshTokens.RevokeCurrentRefreshToken();
        return result.ToActionResult(HttpContext);
    }

    [Authorize]
    [HttpPost("logout-all", Name = "logout-all")]
    [ApiDocumentation("logout-all")]
    public async Task<IActionResult> LogoutAll()
    {
        Result<string> result = await refreshTokens.RevokeAllCurrentUserTokens();
        return result.ToActionResult(HttpContext);
    }

    [AllowAnonymous]
    [HttpPost("verify-user", Name = "verify-user")]
    [ApiDocumentation("verify-user")]
    public async Task<IActionResult> VerifyUser([FromBody] VerifyAccountRequest request)
    {
        Result<string> result = await userService.VerifyUser(request);
        return result.ToActionResult(HttpContext);
    }

    [AllowAnonymous]
    [HttpPost("request-password-reset", Name = "request-password-reset")]
    [ApiDocumentation("request-password-reset")]
    public async Task<IActionResult> RequestPasswordReset([FromBody] SendResetPasswordEmailRequest request)
    {
        Result<string> result = await emailService.SendResetPasswordEmail(request.Email);
        return result.ToActionResult(HttpContext);
    }

    [AllowAnonymous]
    [HttpPost("reset-password", Name = "reset-password")]
    [ApiDocumentation("reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request)
    {
        Result<string> result = await userService.ResetPassword(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize]
    [HttpPost("change-password", Name = "change-password")]
    [ApiDocumentation("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        Result<string> result = CurrentUserId is string userId
            ? await userService.ChangePassword(userId, request)
            : Result<string>.Unauthorized("The authenticated user could not be identified.");
        return result.ToActionResult(HttpContext);
    }

    [Authorize]
    [HttpPatch("update-recovery-email", Name = "update-recovery-email")]
    [ApiDocumentation("update-recovery-email")]
    public async Task<IActionResult> UpdateRecoveryEmail([FromBody] UpdateRecoveryEmailRequest request)
    {
        Result<string> result = CurrentUserId is string userId
            ? await userService.UpdateRecoveryEmail(userId, request.Email)
            : Result<string>.Unauthorized("The authenticated user could not be identified.");
        return result.ToActionResult(HttpContext);
    }

    [Authorize]
    [HttpPost("request-change-email", Name = "request-change-email")]
    [ApiDocumentation("request-change-email")]
    public async Task<IActionResult> RequestChangeEmail([FromBody] ChangeEmailRequest request)
    {
        Result<string> result = await emailService.SendChangeEmail(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize]
    [HttpPatch("change-email", Name = "change-email")]
    [ApiDocumentation("change-email")]
    public async Task<IActionResult> ChangeEmail([FromBody] ChangeEmailRequestDto request)
    {
        Result<string> result = CurrentUserId is string userId
            ? await userService.ChangeEmail(userId, request)
            : Result<string>.Unauthorized("The authenticated user could not be identified.");
        return result.ToActionResult(HttpContext);
    }
}