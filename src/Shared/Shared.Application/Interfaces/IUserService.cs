
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Pagination;
using Nexora.Models.Results;

namespace Shared.Application.Interfaces
{
    public interface IUserService
    {
        Task<Result<string>> CreateUsers<TRequest>(IEnumerable<TRequest> requests, Func<TRequest, ApplicationUser, ApplicationRole, UserType, Result<bool>> configureUser)
    where TRequest : CreateUserRequest;
        Task<Result<string>> VerifyUser(VerifyAccountRequest request);
        Task<Result<LoggedInUserResponse>> UserLogin(LoginRequest request);
        Task<Result<string>> ResetPassword(ResetPasswordRequest request);
        Task<Result<string>> ChangePassword(string userId, ChangePasswordRequest request);
        Task<Result<string>> UpdateRecoveryEmail(string userId, string email);
        Task<Result<string>> ChangeEmail(string userId, ChangeEmailRequestDto request);
        Task<int> DeleteUnconfirmedUsers(int retentionDays);
        Task<Result<string>> CreateUser(CreateUserRequest request, Func<ApplicationUser, ApplicationRole, UserType, Result<bool>> configureUser);
        Task<Result<LoggedInUserResponse>> GenerateUserSession(ApplicationUser user, ApplicationUserRole userRole);
        Task<Result<string>> UnlockUser(GetUserRequest request);
        Task<Result<UnlockUsersResponse>> UnlockUsers(UnlockUsersRequest request);
        Task<Result<UserResponse>> GetUser(GetUserRequest request);
        Task<Result<string>> ToggleUserStatus(GetUserRequest request);
        Task<Result<ToggleUsersStatusResponse>> ToggleUsersStatus(ToggleUsersStatusRequest request);
        Task<Result<PagedResponse<UserResponse>>> GetUsers(GetUsersRequest request);
        Task<Result<UserStatisticsResponse>> GetUserStatistics();
    }
}
