namespace Nexora.Models.Dtos.Responses
{
    public class JwtTokenResponse
    {
        public string? Token { get; set; }
        public string? Issuer { get; set; }
        public DateTime IssuedAt { get; set; }
        public DateTime? Expires { get; set; }
    }
}