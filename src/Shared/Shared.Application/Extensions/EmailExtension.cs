using System.Net;
using MimeKit;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Enums;
using Shared.Application.Infrastructures;

namespace Shared.Application.Extensions
{
    public class EmailExtension
    {
        private static string GetFilePath(string path)
        {
            string filePath = Path.Combine(AppContext.BaseDirectory, path);

            using StreamReader streamReader = new(filePath);

            return streamReader.ReadToEnd();
        }

        public static EmailDataRequest CreateUserEmailData(EmailRequest request)
        {
            MimeMessage emailMessage = new MimeMessage();

            MailboxAddress from = new MailboxAddress(request.FromName, request.FromEmail!);
            emailMessage.From.Add(from);

            MailboxAddress to = new MailboxAddress(request.ToName, request.ToEmail!);
            emailMessage.To.Add(to);

            emailMessage.Subject = $"Verify Account";

            emailMessage.Date = DateTime.Now;

            string templatePath = EmailTemplatePath.Default.GetStringValue();
            string MailText = GetFilePath(templatePath);

            string encodedUsername = MessageEncoder.EncodeString(request.ToEmail!);
            string encodedEmailConfirmationToken = MessageEncoder.EncodeString(request.EmailConfirmationToken!);
            string encodedResetPasswordToken = MessageEncoder.EncodeString(request.ResetPasswordToken!);

            string url = $"{request.AppUrl?.TrimEnd('/')}/user_create?q={encodedUsername}&w={encodedEmailConfirmationToken}&e={encodedResetPasswordToken}&i=cu";

            MailText = MailText.Replace("[Header]", $"Hello {WebUtility.HtmlEncode(request.ToName)}").
                Replace("[Body]", $"Your registration was successful.\n" +
                   $"To verify your account, click on the button below to change your password.")
                .Replace("[Button-Text]", "Reset Password")
                .Replace("[intro]", "Welcome to our Nexora")
                .Replace("[url]", WebUtility.HtmlEncode(url));

            BodyBuilder emailBodyBuilder = new BodyBuilder();
            emailBodyBuilder.HtmlBody = MailText;
            emailMessage.Body = emailBodyBuilder.ToMessageBody();

            EmailDataRequest emailData = new()
            {
                MessageBody = emailMessage
            };

            return emailData;
        }

        public static EmailDataRequest ResetPasswordEmailData(EmailRequest request)
        {
            MimeMessage emailMessage = new();

            MailboxAddress from = new MailboxAddress(request.FromName, request.FromEmail!);
            emailMessage.From.Add(from);

            MailboxAddress to = new MailboxAddress(request.ToName, request.ToEmail!);
            emailMessage.To.Add(to);

            emailMessage.Subject = "Password Reset";

            emailMessage.Date = DateTime.Now;

            string templatePath = EmailTemplatePath.Default.GetStringValue();
            string mailText = GetFilePath(templatePath);

            string encodedToken = MessageEncoder.EncodeString(request.ResetPasswordToken!);
            string encodedEmail = MessageEncoder.EncodeString(request.ToEmail!);

            string url = $"{request.AppUrl?.TrimEnd('/')}/reset_password?q={encodedEmail}&w={encodedToken}&i=rp";

            mailText = mailText.Replace("[Header]", $"Hello {WebUtility.HtmlEncode(request.ToName)}")
                .Replace("[Body]", "Please, click on the link below to reset your password.\n")
                .Replace("[Button-Text]", "Reset password")
                .Replace("[intro]", "Follow the prompt to reset your password")
                .Replace("[url]", WebUtility.HtmlEncode(url));

            BodyBuilder emailBodyBuilder = new BodyBuilder();
            emailBodyBuilder.HtmlBody = mailText;
            emailMessage.Body = emailBodyBuilder.ToMessageBody();

            EmailDataRequest emailData = new EmailDataRequest()
            {
                MessageBody = emailMessage
            };

            return emailData;
        }

        public static EmailDataRequest ChangeEmailData(EmailRequest request)
        {
            MimeMessage emailMessage = new();

            MailboxAddress from = new MailboxAddress(request.FromName, request.FromEmail!);
            emailMessage.From.Add(from);

            MailboxAddress to = new MailboxAddress(request.ToName, request.ToEmail!);
            emailMessage.To.Add(to);

            emailMessage.Subject = "Change Email";

            emailMessage.Date = DateTime.Now;

            string templatePath = EmailTemplatePath.Default.GetStringValue();
            string mailText = GetFilePath(templatePath);

            string encodedChangeEmailToken = MessageEncoder.EncodeString(request.ChangeEmailToken!);
            string encodedNewEmail = MessageEncoder.EncodeString(request.NewEmail!);

            string url = $"{request.AppUrl?.TrimEnd('/')}/change_email?q={encodedNewEmail}&w={encodedChangeEmailToken}&i=ce";

            mailText = mailText.Replace("[Header]", $"Hello {WebUtility.HtmlEncode(request.ToName)}")
                .Replace("[Body]", "Please, click on the link below to change your email.")
                .Replace("[Button-Text]", "Change email")
                .Replace("[intro]", "Follow the prompt to change your email")
                .Replace("[url]", WebUtility.HtmlEncode(url));

            BodyBuilder emailBodyBuilder = new BodyBuilder();
            emailBodyBuilder.HtmlBody = mailText;
            emailMessage.Body = emailBodyBuilder.ToMessageBody();

            EmailDataRequest emailData = new EmailDataRequest()
            {
                MessageBody = emailMessage
            };

            return emailData;
        }
    }
}