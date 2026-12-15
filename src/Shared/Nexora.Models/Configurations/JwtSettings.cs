namespace Nexora.Models.Configurations
{
    public class JwtSettings
    {
        public string? Secret { get; set; }
        public string Expires { get; set; } = string.Empty;
        public string? Issuer { get; set; }
        public string? Audience { get; set; }
    }
}