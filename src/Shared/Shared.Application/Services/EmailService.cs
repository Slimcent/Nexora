using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Nexora.Models.Configurations;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Entities.Identity;
using Shared.Application.Interfaces;
using MailKit.Net.Smtp;
using MailKit.Security;
using Shared.Application.Extensions;
using Nexora.BackgroundTasks.Interfaces;
using Nexora.Models.Results;
using Nexora.Data.Interfaces;
using Shared.Application.BackgroundTasks;

namespace Shared.Application.Services
{
    public class EmailService : IEmailService
    {
        private readonly IServiceFactory _serviceFactory;
        private readonly EmailSettings _emailSettings;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ILogger<EmailService> _logger;

        public EmailService(IServiceFactory serviceFactory)
        {
            _serviceFactory = serviceFactory;
            _emailSettings = serviceFactory.GetService<EmailSettings>();
            _userManager = serviceFactory.GetService<UserManager<ApplicationUser>>();
            _logger = serviceFactory.GetService<ILogger<EmailService>>();
        }

        public async Task SendCreateUserEmail(CreateUserEmailRequest request)
        {
            _logger.LogInformation("Create user email request received for user {UserId}.", request.UserId);

            string? firstName = request.FirstName;
            string? email = request.Email;
            string? emailConfirmationToken = request.EmailConfirmationToken;
            string? resetPasswordToken = request.ResetPasswordToken;

            if (!string.IsNullOrWhiteSpace(request.UserId))
            {
                ApplicationUser? user = await _userManager.FindByIdAsync(request.UserId);

                if (user is null)
                {
                    _logger.LogWarning("Account email skipped because user {UserId} was not found.", request.UserId);

                    return;
                }

                firstName = user.FirstName;
                email = user.Email;

                emailConfirmationToken = await _userManager.GenerateEmailConfirmationTokenAsync(user);
                resetPasswordToken = await _userManager.GeneratePasswordResetTokenAsync(user);
            }

            EmailRequest emailRequest = new()
            {
                FromName = _emailSettings.SenderName,
                FromEmail = _emailSettings.SenderEmail,
                ToName = firstName,
                ToEmail = email,
                AppUrl = _emailSettings.AppUrl,
                EmailConfirmationToken = emailConfirmationToken,
                ResetPasswordToken = resetPasswordToken
            };

            EmailDataRequest emailData = EmailExtension.CreateUserEmailData(emailRequest);

            await SendEmail(emailData);

            _logger.LogInformation("Create user email processing completed for user {UserId}.", request.UserId);
        }

        public Task<Result<string>> SendResetPasswordEmail(string email)
        {
            _serviceFactory.GetService<IBackgroundTaskQueue>().Enqueue<SendResetPasswordEmailTask, SendResetPasswordEmailRequest>(new SendResetPasswordEmailRequest { Email = email });
            return Task.FromResult(Result<string>.Success("If an account exists for the supplied email, a password reset link will be sent."));
        }

        public async Task SendResetPasswordEmail(SendResetPasswordEmailRequest request)
        {
            ApplicationUser? user = await _userManager.FindByEmailAsync(request.Email.Trim());
            if (user is null || !user.Active || string.IsNullOrWhiteSpace(user.Email))
            {
                return;
            }

            string token = await _userManager.GeneratePasswordResetTokenAsync(user);
            EmailRequest emailRequest = new()
            {
                FromName = _emailSettings.SenderName,
                FromEmail = _emailSettings.SenderEmail,
                ToName = user.FirstName,
                ToEmail = user.Email,
                AppUrl = _emailSettings.AppUrl,
                ResetPasswordToken = token
            };

            await SendEmail(EmailExtension.ResetPasswordEmailData(emailRequest));
            _logger.LogInformation("Password reset email processing completed for user {UserId}.", user.Id);
        }

        public async Task<Result<string>> SendChangeEmail(ChangeEmailRequest request)
        {
            string? userId = _serviceFactory.GetService<ICurrentUser>().UserId;
            if (string.IsNullOrWhiteSpace(userId))
            {
                return Result<string>.Unauthorized("Account is unavailable.");
            }

            ApplicationUser? user = await _userManager.FindByIdAsync(userId);
            if (user is null || !user.Active)
            {
                return Result<string>.Unauthorized("Account is unavailable.");
            }

            string newEmail = request.NewEmail.Trim();
            if (string.IsNullOrWhiteSpace(user.RecoveryEmail))
            {
                return Result<string>.ValidationError("Configure a recovery email before requesting an email change.");
            }

            if (_userManager.NormalizeEmail(newEmail) == user.NormalizedEmail)
            {
                return Result<string>.ValidationError("The new email must differ from the current email.");
            }

            SendChangeEmailRequest email = new(user.Id, newEmail);
            _serviceFactory.GetService<IBackgroundTaskQueue>().Enqueue<SendChangeEmailTask, SendChangeEmailRequest>(email);
            return Result<string>.Success("A link to change your email will be sent to your recovery address.");
        }

        public async Task SendChangeEmail(SendChangeEmailRequest request)
        {
            ApplicationUser? user = await _userManager.FindByIdAsync(request.UserId);
            if (user is null || !user.Active || string.IsNullOrWhiteSpace(user.RecoveryEmail))
            {
                return;
            }

            string token = await _userManager.GenerateChangeEmailTokenAsync(user, request.NewEmail);
            EmailRequest email = new()
            {
                FromName = _emailSettings.SenderName,
                FromEmail = _emailSettings.SenderEmail,
                ToName = user.FirstName,
                ToEmail = user.RecoveryEmail,
                AppUrl = _emailSettings.AppUrl,
                NewEmail = request.NewEmail,
                ChangeEmailToken = token
            };

            await SendEmail(EmailExtension.ChangeEmailData(email));
            _logger.LogInformation("Change email processing completed for user {UserId}.", user.Id);
        }

        public async Task SendOrganisationInvitationEmail(OrganisationInvitationEmailRequest request)
        {
            _logger.LogInformation("Sending organisation invitation email for invitation {InvitationId}.", request.InvitationId);

            EmailRequest emailRequest = new()
            {
                FromName = _emailSettings.SenderName,
                FromEmail = _emailSettings.SenderEmail,
                ToName = request.Email,
                ToEmail = request.Email,
                AppUrl = _emailSettings.AppUrl,
                InvitationId = request.InvitationId,
                InvitationToken = request.Token,
                OrganisationName = request.OrganisationName,
                RoleName = request.RoleName,
                InvitationExpiresAt = request.ExpiresAt
            };

            EmailDataRequest emailData = EmailExtension.OrganisationInvitationEmailData(emailRequest);

            await SendEmail(emailData);

            _logger.LogInformation("Organisation invitation email sent successfully for invitation {InvitationId}.", request.InvitationId);
        }

        protected virtual async Task SendEmail(EmailDataRequest request)
        {
            using SmtpClient client = new();

            try
            {
                SecureSocketOptions tls = _emailSettings.Port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
                await client.ConnectAsync(_emailSettings.Server!, _emailSettings.Port, tls);
                await client.AuthenticateAsync(_emailSettings.SenderEmail!, _emailSettings.Password!);
                await client.SendAsync(request.MessageBody!);
                await client.DisconnectAsync(true);

                _logger.LogInformation("Email sent successfully.");
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Email delivery failed.");
                throw;
            }
        }
    }
}