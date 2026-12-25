using Nexora.Models.Pagination;

namespace Nexora.Models.Dtos.Requests
{
    public class StaffRequest
    {
    }

    /// <summary>
    /// Represents the information required to create a staff member.
    /// </summary>
    public class CreateStaffRequest : CreateUserRequest
    {
    }

    public sealed class GetStaffRequest
    {
        public string UserId { get; set; } = string.Empty;
    }

    public class GetStaffsRequest : RequestParameters
    {
        public string? RoleId { get; set; }
        public long? GenderId { get; set; }
        public bool? StaffActive { get; set; }
        public bool? UserActive { get; set; }
        public string? StartDate { get; set; }
        public string? EndDate { get; set; }
    }
}