using Nexora.Models.Dtos.Requests;
using Nexora.Models.Results;

namespace Shared.Application.Interfaces
{
    public interface IEmailService
    {
        Task<Result<string>> SendResetPasswordEmail(string email);
        Task SendResetPasswordEmail(SendResetPasswordEmailRequest request);
        Task<Result<string>> SendChangeEmail(ChangeEmailRequest request);
        Task SendChangeEmail(SendChangeEmailRequest request);
        Task SendCreateUserEmail(CreateUserEmailRequest request);
        Task SendOrganisationInvitationEmail(OrganisationInvitationEmailRequest request);
    }
}