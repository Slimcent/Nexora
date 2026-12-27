using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Pagination;
using Nexora.Models.Results;

namespace Shared.Application.Interfaces;

public interface IOrganisationInvitationService
{
    Task<Result<ValidateInvitationResponse>> ValidateInvitation(InvitationTokenRequest request);
    Task<Result<string>> AcceptInvitation(AcceptInvitationRequest request);
    Task<Result<string>> CreateInvitation(CreateInvitationRequest request);
    Task<Result<int>> CreateInvitations(CreateInvitationsRequest request);
    Task<Result<OrganisationInvitationResponse>> GetInvitation(GetInvitationRequest request);
    Task<Result<PagedResponse<OrganisationInvitationResponse>>> GetInvitations(GetInvitationsRequest request);
    Task<Result<PagedResponse<OrganisationInvitationResponse>>> GetUserInvitations(GetUserInvitationsRequest request);
    Task<Result<string>> DeclineInvitation(InvitationTokenRequest request);
    Task<Result<string>> RevokeInvitation(InvitationIdRequest request);
    Task<Result<string>> ResendInvitation(InvitationIdRequest request);
    Task<Result<InvitationStatisticsResponse>> GetInvitationStatistics(GetInvitationStatisticsRequest request);
    Task<Result<PagedResponse<OrganisationInvitationsResponse>>> GetOrganisationInvitations(GetOrganisationInvitationsRequest request);
}