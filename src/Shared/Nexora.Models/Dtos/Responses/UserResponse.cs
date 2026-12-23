namespace Nexora.Models.Dtos.Responses
{
    public class UserResponse
    {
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
}
