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
}