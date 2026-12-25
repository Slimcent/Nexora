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

        public static EmailSettings Validate(this EmailSettings email)
        {
            if (string.IsNullOrWhiteSpace(email.Server))
                throw new InvalidOperationException("The email server was not found.");

            if (string.IsNullOrWhiteSpace(email.AppUrl))
                throw new InvalidOperationException("The App URL was not found.");

            if (string.IsNullOrWhiteSpace(email.SenderEmail))
                throw new InvalidOperationException("The sender email was not found.");

            if (string.IsNullOrWhiteSpace(email.SenderName))
                throw new InvalidOperationException("The sender name was not found.");

            if (string.IsNullOrWhiteSpace(email.Password))
                throw new InvalidOperationException("The sender password was not found.");

            if (email.Port <= 0 || email.Port > 65535)
                throw new InvalidOperationException("The email port must be between 1 and 65535.");

            if (!Uri.TryCreate(email.AppUrl, UriKind.Absolute, out Uri? address) ||
                address.Scheme is not ("http" or "https") || address.UserInfo.Length != 0 ||
                address.Query.Length != 0 || address.Fragment.Length != 0)
                throw new InvalidOperationException("The App URL must be an absolute HTTP or HTTPS URL without credentials, a query or a fragment.");

            if (!System.Net.Mail.MailAddress.TryCreate(email.SenderEmail, out System.Net.Mail.MailAddress? sender) ||
                sender.Address != email.SenderEmail)
                throw new InvalidOperationException("The sender email must be a valid email address.");

            return email;
        }
    }
}