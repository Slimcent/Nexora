using System.Text;
using Nexora.Models.Configurations;

namespace Nexora.Models.Extensions
{
    public static class ConfigurationValidationExtension
    {
        public static JwtSettings Validate(this JwtSettings jwt)
        {
            if (string.IsNullOrWhiteSpace(jwt.Secret))
                throw new InvalidOperationException("The JWT secret was not found.");

            if (Encoding.UTF8.GetByteCount(jwt.Secret) < 32)
                throw new InvalidOperationException("The JWT signing key must be at least 32 UTF-8 bytes.");

            if (string.IsNullOrWhiteSpace(jwt.Issuer))
                throw new InvalidOperationException("The JWT issuer was not found.");

            if (string.IsNullOrWhiteSpace(jwt.Audience))
                throw new InvalidOperationException("The JWT audience was not found.");

            if (!double.TryParse(jwt.Expires, out double hours) || !double.IsFinite(hours) || hours <= 0)
                throw new InvalidOperationException("The JWT expiration value must be greater than zero.");

            return jwt;
        }
    }
}
