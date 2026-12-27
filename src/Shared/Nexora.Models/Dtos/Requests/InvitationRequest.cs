using Nexora.Models.Pagination;

namespace Nexora.Models.Dtos.Requests
{
    public class InvitationRequest
    {
        public string Email { get; set; } = string.Empty;
        public string RoleId { get; set; } = string.Empty;
    }

    public class InvitationIdRequest
    {
        public string InvitationId { get; set; } = string.Empty;
    }

    public class CreateInvitationRequest
    {
        public string OrganisationId { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string RoleId { get; set; } = string.Empty;
    }

    public class OrganisationInvitationEmailRequest
    {
        public string InvitationId { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string OrganisationName { get; set; } = string.Empty;
        public string RoleName { get; set; } = string.Empty;
        public string Token { get; set; } = string.Empty;
        public DateTimeOffset ExpiresAt { get; set; }
    }

    public class CreateInvitationsRequest
    {
        public string OrganisationId { get; set; } = string.Empty;
        public List<InvitationRequest> Invitations { get; set; } = [];
    }

    public class GetInvitationRequest
    {
        public string InvitationId { get; set; } = string.Empty;
    }

    public class GetInvitationsRequest : RequestParameters
    {
        public string OrganisationId { get; set; } = string.Empty;
        public string? RoleId { get; set; }
        public long? InvitationStatusId { get; set; }
        public bool? Active { get; set; }
        public string? StartDate { get; set; }
        public string? EndDate { get; set; }
    }

    public class GetUserInvitationsRequest : RequestParameters
    {
        public string? UserId { get; set; }
        public string? OrganisationId { get; set; }
        public long? InvitationStatusId { get; set; }
        public string? StartDate { get; set; }
        public string? EndDate { get; set; }
    }

    public class InvitationTokenRequest
    {
        public string InvitationId { get; set; } = string.Empty;
        public string Token { get; set; } = string.Empty;
    }

    public class AcceptInvitationRequest
    {
        public string InvitationId { get; set; } = string.Empty;
        public string Token { get; set; } = string.Empty;
        public string? FirstName { get; set; }
        public string? LastName { get; set; }
        public string? Password { get; set; }
        public string? ConfirmPassword { get; set; }
    }

    public class GetInvitationStatisticsRequest
    {
        public string OrganisationId { get; set; } = string.Empty;
        public string? RoleId { get; set; }
        public bool? Active { get; set; }
        public string? StartDate { get; set; }
        public string? EndDate { get; set; }
    }

    public class GetOrganisationInvitationsRequest : RequestParameters
    {
        public string? OrganisationId { get; set; }
        public string? RoleId { get; set; }
        public long? InvitationStatusId { get; set; }
        public bool? OrganisationActive { get; set; }
        public bool? InvitationActive { get; set; }
        public string? StartDate { get; set; }
        public string? EndDate { get; set; }
    }
}