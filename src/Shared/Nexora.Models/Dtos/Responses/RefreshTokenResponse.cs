namespace Nexora.Models.Dtos.Responses
{
    public class RefreshTokenResponse
    {
        public required string RefreshToken { get; set; }

        public DateTimeOffset ExpiresAt { get; set; }
    }
}