namespace Nexora.Models.Dtos.Responses
{
    public class InvitationResponse
    {

    }

    public class OrganisationInvitationResponse
    {
        public string InvitationId { get; set; } = string.Empty;
        public string OrganisationId { get; set; } = string.Empty;
        public string OrganisationName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string RoleId { get; set; } = string.Empty;
        public string? Role { get; set; }
        public long InvitationStatusId { get; set; }
        public string InvitationStatus { get; set; } = string.Empty;
        public DateTimeOffset ExpiresAt { get; set; }
        public DateTimeOffset? AcceptedAt { get; set; }
        public bool Active { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class ValidateInvitationResponse
    {
        public string InvitationId { get; set; } = string.Empty;
        public string OrganisationId { get; set; } = string.Empty;
        public string OrganisationName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string RoleId { get; set; } = string.Empty;
        public string? Role { get; set; }
        public bool UserExists { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
    }

    public class InvitationStatisticsResponse
    {
        public long TotalInvitations { get; set; }
        public long PendingInvitations { get; set; }
        public long AcceptedInvitations { get; set; }
        public long DeclinedInvitations { get; set; }
        public long RevokedInvitations { get; set; }
        public long ExpiredInvitations { get; set; }
        public long ActiveInvitations { get; set; }
        public long InactiveInvitations { get; set; }
    }

    public class OrganisationInvitationsResponse
    {
        public string OrganisationId { get; set; } = string.Empty;
        public string OrganisationName { get; set; } = string.Empty;
        public bool Active { get; set; }
        public InvitationStatisticsResponse Statistics { get; set; } = new();
        public IEnumerable<OrganisationInvitationResponse> Invitations { get; set; } = [];
    }
}
