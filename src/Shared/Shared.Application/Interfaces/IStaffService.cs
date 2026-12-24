using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Pagination;
using Nexora.Models.Results;

namespace Shared.Application.Interfaces;

public interface IStaffService
{
    Task<Result<string>> CreateStaff(CreateStaffRequest request);
    Task<Result<string>> UpdateStaff(UpdateStaffRequest request);
    Task<Result<string>> ToggleStaffStatus(ToggleStaffStatusRequest request);
    Task<Result<StaffDetailsResponse>> GetStaff(GetStaffRequest request);
    Task<Result<string>> CreateStaffs(IEnumerable<CreateStaffRequest> requests);
    Task<Result<PagedResponse<StaffDetailsResponse>>> GetStaffs(GetStaffsRequest request);
    Task<Result<StaffStatisticsResponse>> GetStaffStatistics();
}