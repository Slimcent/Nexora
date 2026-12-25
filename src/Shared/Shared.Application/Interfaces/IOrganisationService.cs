using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Pagination;
using Nexora.Models.Results;

namespace Shared.Application.Interfaces;

public interface IOrganisationService
{
    Task<Result<string>> CreateOrganisation(CreateOrganisationRequest request);
    Task<Result<string>> UpdateOrganisation(UpdateOrganisationRequest request);
    Task<Result<string>> ToggleOrganisationStatus(ToggleOrganisationStatusRequest request);
    Task<Result<OrganisationDetailsResponse>> GetOrganisation(GetOrganisationRequest request);
    Task<Result<List<UserOrganisationResponse>>> GetUserOrganisations(string? userId = null);
    Task<Result<LoggedInUserResponse>> SelectOrganisation(GetOrganisationRequest request);
    Task<Result<PagedResponse<OrganisationResponse>>> GetOrganisations(GetOrganisationsRequest request);
    Task<Result<PagedResponse<OrganisationMemberResponse>>> GetOrganisationMembers(GetOrganisationMembersRequest request);
    Task<Result<OrganisationMemberResponse>> GetOrganisationMember(GetOrganisationMemberRequest request);
    Task<Result<string>> ToggleOrganisationMemberStatus(GetOrganisationMemberRequest request);
    Task<Result<string>> LeaveOrganisation(GetOrganisationRequest request);
    Task<Result<OrganisationStatisticsResponse>> GetOrganisationStatistics();
}