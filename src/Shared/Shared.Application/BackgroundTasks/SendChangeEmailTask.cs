using Nexora.BackgroundTasks.Interfaces;
using Nexora.Models.Dtos.Requests;
using Shared.Application.Interfaces;

namespace Shared.Application.BackgroundTasks;

public class SendChangeEmailTask(IEmailService emailService) : IBackgroundTask<SendChangeEmailRequest>
{
    public Task ExecuteAsync(SendChangeEmailRequest request)
    {
        return emailService.SendChangeEmail(request);
    }
}