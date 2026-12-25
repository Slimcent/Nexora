using Nexora.BackgroundTasks.Interfaces;
using Nexora.Models.Dtos.Requests;
using Shared.Application.Interfaces;

namespace Shared.Application.BackgroundTasks
{
    public class SendCreateUserEmailTask : IBackgroundTask<CreateUserEmailRequest>
    {
        private readonly IEmailService _emailService;

        public SendCreateUserEmailTask(IEmailService emailService)
        {
            _emailService = emailService;
        }

        public async Task ExecuteAsync(CreateUserEmailRequest request)
        {
            await _emailService.SendCreateUserEmail(request);
        }
    }
}