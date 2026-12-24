namespace Nexora.Models.Dtos.Responses
{
    public class UserResponse
    {
        public string UserId { get; set; } = string.Empty;
        public string FirstName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;
        public string? UserName { get; set; }
        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }
        public long UserTypeId { get; set; }
        public string? UserType { get; set; }
        public long? GenderId { get; set; }
        public string? Gender { get; set; }
        public bool Active { get; set; }
        public bool EmailConfirmed { get; set; }
        public DateTime CreatedAt { get; set; }
        public List<UserRoleResponse> Roles { get; set; } = [];
    }

    public class UserRoleResponse
    {
        public string RoleId { get; set; } = string.Empty;
        public string? Role { get; set; }
        public string RoleCode { get; set; } = string.Empty;
        public long RoleTypeId { get; set; }
        public string? RoleType { get; set; }
        public string? OrganisationId { get; set; }
        public string? OrganisationName { get; set; }
        public string? MembershipId { get; set; }
        public bool? MembershipActive { get; set; }
        public bool Active { get; set; }
    }

    public class LoggedInUserResponse
    {
        public JwtToken? JwtToken { get; set; }
        public string? UserType { get; set; }
        public string? FullName { get; set; }
        public string Email { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public bool RequiresOrganisationSelection { get; set; }
        public string? CurrentOrganisationId { get; set; }
        public List<MenuClaimsResponse> MenuItems { get; set; } = [];
    }

    public class JwtToken
    {
        public string? Token { get; set; }
        public string? Issuer { get; set; }
        public DateTime IssuedAt { get; set; }
        public DateTime? Expires { get; set; }
    }

    public class UserStatisticsResponse
    {
        public long TotalUsers { get; set; }
        public long ActiveUsers { get; set; }
        public long InactiveUsers { get; set; }
        public long TotalStaff { get; set; }
        public long TotalCustomers { get; set; }
        public long ActiveStaff { get; set; }
        public long InactiveStaff { get; set; }
        public long ActiveCustomers { get; set; }
        public long InactiveCustomers { get; set; }
        public long ConfirmedUsers { get; set; }
        public long UnconfirmedUsers { get; set; }
        public long UsersRegisteredToday { get; set; }
        public long UsersRegisteredThisMonth { get; set; }
        public long UsersRegisteredThisYear { get; set; }
    }

    public class UnlockUsersResponse
    {
        public List<UnlockedUserResponse> Unlocked { get; set; } = [];
        public List<SkippedUserResponse> Skipped { get; set; } = [];
    }

    public class UnlockedUserResponse
    {
        public string UserId { get; set; } = string.Empty;
        public string? Email { get; set; }
    }

public class ToggleUsersStatusResponse
{
    public List<ToggledUserResponse> Toggled { get; set; } = [];
    public List<SkippedUserResponse> Skipped { get; set; } = [];
}

public class ToggledUserResponse
{
    public string UserId { get; set; } = string.Empty;
    public string? Email { get; set; }
    public bool Active { get; set; }
    }
}