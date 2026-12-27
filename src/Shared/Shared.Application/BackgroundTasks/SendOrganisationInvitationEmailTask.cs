using Nexora.BackgroundTasks.Interfaces;
using Nexora.Models.Dtos.Requests;
using Shared.Application.Interfaces;

namespace Shared.Application.BackgroundTasks;

public class SendOrganisationInvitationEmailTask : IBackgroundTask<OrganisationInvitationEmailRequest>
{
    private readonly IEmailService _emailService;

    public SendOrganisationInvitationEmailTask(IEmailService emailService)
    {
        _emailService = emailService;
    }

    public async Task ExecuteAsync(OrganisationInvitationEmailRequest request)
    {
        await _emailService.SendOrganisationInvitationEmail(request);
    }
}