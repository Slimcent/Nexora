using MimeKit;

namespace Nexora.Models.Dtos.Requests
{
    public class EmailRequest
    {
        public string? ToEmail { get; set; }
        public string? FromEmail { get; set; }
        public string? ToName { get; set; }
        public string? FromName { get; set; }
        public string? AppUrl { get; set; }
        public string? EmailConfirmationToken { get; set; }
        public string? ChangeEmailToken { get; set; }
        public string? ResetPasswordToken { get; set; }
        public string? NewEmail { get; set; }
        public string? RecoveryEmail { get; set; }
        public string? InvitationId { get; set; }
        public string? InvitationToken { get; set; }
        public string? OrganisationName { get; set; }
        public string? RoleName { get; set; }
        public DateTimeOffset? InvitationExpiresAt { get; set; }
    }

    public class EmailDataRequest
    {
        public MimeMessage? MessageBody { get; set; }
    }
}