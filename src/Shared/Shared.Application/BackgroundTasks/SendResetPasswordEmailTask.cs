using Nexora.BackgroundTasks.Interfaces;
using Nexora.Models.Dtos.Requests;
using Shared.Application.Interfaces;

namespace Shared.Application.BackgroundTasks;

public class SendResetPasswordEmailTask(IEmailService emailService) : IBackgroundTask<SendResetPasswordEmailRequest>
{
    public Task ExecuteAsync(SendResetPasswordEmailRequest request)
    {
        return emailService.SendResetPasswordEmail(request);
    }
}