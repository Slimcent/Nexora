using Nexora.Data.DependencyInjection;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Api.Extensions;
using Nexora.IntegrationTests.Shared.Application.Infrastructures.Authorization;
using Nexora.Models.Configurations;
using Nexora.Models.Extensions;
using Xunit;

namespace Nexora.IntegrationTests.Api.Extensions;

public class EmailSettingsTests
{
    [Theory]
    [InlineData(false, "reset_password", "rp", "recipient@example.test")]
    [InlineData(true, "change_email", "ce", "new@example.test")]
    public void AccountEmailLinksRoundTripEncodedFields(bool changeEmail, string page, string operation, string encodedAddress)
    {
        Nexora.Models.Dtos.Requests.EmailRequest request = new()
        {
            FromName = "Nexora",
            FromEmail = "sender@example.test",
            ToName = "<Test>",
            ToEmail = "recipient@example.test",
            NewEmail = "new@example.test",
            AppUrl = "https://nexora.example.test/",
            ResetPasswordToken = "reset+token/=",
            ChangeEmailToken = "change+token/="
        };

        Nexora.Models.Dtos.Requests.EmailDataRequest emailData = changeEmail
            ? global::Shared.Application.Extensions.EmailExtension.ChangeEmailData(request)
            : global::Shared.Application.Extensions.EmailExtension.ResetPasswordEmailData(request);

        MimeKit.MimeMessage message = Assert.IsType<MimeKit.MimeMessage>(emailData.MessageBody);
        Assert.Equal(request.FromEmail, Assert.Single(message.From.Mailboxes).Address);
        Assert.Equal(request.ToEmail, Assert.Single(message.To.Mailboxes).Address);
        string body = Assert.IsType<string>(message.HtmlBody);
        Assert.Contains("Hello &lt;Test&gt;", body);
        Assert.DoesNotContain("[Button-Text]", body);
        string html = System.Net.WebUtility.HtmlDecode(body);
        string prefix = $"https://nexora.example.test/{page}?";
        int start = html.IndexOf(prefix, StringComparison.Ordinal);
        Assert.True(start >= 0);
        string url = html[start..html.IndexOf('"', start)];
        Dictionary<string, Microsoft.Extensions.Primitives.StringValues> query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri(url).Query);
        Assert.Equal(operation, query["i"].ToString());
        Assert.Equal(encodedAddress, global::Shared.Application.Infrastructures.MessageEncoder.DecodeString(query["q"].ToString()));
        Assert.Equal(changeEmail ? request.ChangeEmailToken : request.ResetPasswordToken, global::Shared.Application.Infrastructures.MessageEncoder.DecodeString(query["w"].ToString()));
    }

    [Fact]
    public async Task SmtpServerWithoutStartTlsIsRejectedBeforeAuthentication()
    {
        using System.Net.Sockets.TcpListener listener = new(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        Dictionary<string, string?> settings = JwtTestConfiguration.Values();
        settings["ConnectionStrings:Nexora"] = "Server=(localdb)\\MSSQLLocalDB;Database=NexoraEmailTransportTest;Integrated Security=true;Encrypt=false";
        settings["EmailSettings:Server"] = "127.0.0.1";
        settings["EmailSettings:Port"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddNexoraApi(builder.Configuration);
        builder.Services.AddNexoraData();

        await using WebApplication app = builder.Build();
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        global::Shared.Application.Interfaces.IEmailService email = scope.ServiceProvider.GetRequiredService<global::Shared.Application.Interfaces.IEmailService>();
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(15));

        Task send = email.SendCreateUserEmail(new Nexora.Models.Dtos.Requests.CreateUserEmailRequest
        {
            Email = "recipient@example.test",
            FirstName = "Test",
            EmailConfirmationToken = "test-confirmation",
            ResetPasswordToken = "test-reset"
        });

        using System.Net.Sockets.TcpClient connection = await listener.AcceptTcpClientAsync(timeout.Token);
        using System.Net.Sockets.NetworkStream stream = connection.GetStream();
        using StreamReader reader = new(stream);
        await using StreamWriter writer = new(stream) { NewLine = "\r\n", AutoFlush = true };
        await writer.WriteLineAsync("220 test.example.test ESMTP");
        string greeting = Assert.IsType<string>(await reader.ReadLineAsync(timeout.Token));
        Assert.StartsWith("EHLO ", greeting, StringComparison.OrdinalIgnoreCase);
        await writer.WriteLineAsync("250-test.example.test");
        await writer.WriteLineAsync("250 AUTH PLAIN");

        NotSupportedException error = await Assert.ThrowsAsync<NotSupportedException>(() => send.WaitAsync(timeout.Token));
        Assert.Contains("STARTTLS", error.Message);
        Assert.Contains("MailKit.Net.Smtp.SmtpClient", error.StackTrace);
        string? command = await reader.ReadLineAsync(timeout.Token);
        Assert.True(command is null || command.Equals("QUIT", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(nameof(EmailSettings.Server), null, "The email server was not found.")]
    [InlineData(nameof(EmailSettings.AppUrl), null, "The App URL was not found.")]
    [InlineData(nameof(EmailSettings.SenderEmail), null, "The sender email was not found.")]
    [InlineData(nameof(EmailSettings.SenderName), null, "The sender name was not found.")]
    [InlineData(nameof(EmailSettings.Password), null, "The sender password was not found.")]
    [InlineData(nameof(EmailSettings.Port), "0", "The email port must be between 1 and 65535.")]
    [InlineData(nameof(EmailSettings.Port), "-1", "The email port must be between 1 and 65535.")]
    [InlineData(nameof(EmailSettings.Port), "65536", "The email port must be between 1 and 65535.")]
    [InlineData(nameof(EmailSettings.AppUrl), "javascript:alert(1)", "The App URL must be an absolute HTTP or HTTPS URL without credentials, a query or a fragment.")]
    [InlineData(nameof(EmailSettings.SenderEmail), "invalid", "The sender email must be a valid email address.")]
    public void InvalidEmailSettingsFailDuringApiRegistration(string field, string? value, string message)
    {
        Dictionary<string, string?> values = JwtTestConfiguration.Values();
        values[$"EmailSettings:{field}"] = value;
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(values);

        EmailSettings settings = builder.Configuration.GetSection(nameof(EmailSettings)).Get<EmailSettings>()!;
        Assert.Equal(message, Assert.Throws<InvalidOperationException>(() => settings.Validate()).Message);
        Assert.Equal(message, Assert.Throws<InvalidOperationException>(() => builder.Services.AddNexoraApi(builder.Configuration)).Message);
        Assert.DoesNotContain(builder.Services, x => x.ServiceType == typeof(EmailSettings));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(65535)]
    public async Task DevelopmentDotEnvBindsAndValidatesEmailSettingsBeforeBuildingHost(int port)
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("nexora-email-settings-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, ".env"), $"""
                EmailSettings__Server=localhost
                EmailSettings__Port={port}
                EmailSettings__AppUrl=https://app.example.test
                EmailSettings__SenderName=Test sender
                EmailSettings__SenderEmail=sender@example.test
                EmailSettings__Password=fake-test-password
                """);
            WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ContentRootPath = directory.FullName,
                EnvironmentName = "Development"
            });
            builder.Configuration.Sources.Clear();
            builder.Configuration.AddInMemoryCollection(JwtTestConfiguration.Values().Where(x => x.Key.StartsWith("JwtSettings:", StringComparison.Ordinal)));
            builder.AddLocalEnvironment();
            builder.Services.AddNexoraApi(builder.Configuration);

            await using WebApplication app = builder.Build();
            EmailSettings settings = app.Services.GetRequiredService<EmailSettings>();
            Assert.Same(settings, settings.Validate());
            Assert.Equal(port, settings.Port);
            Assert.Equal("localhost", settings.Server);
            Assert.Equal("https://app.example.test", settings.AppUrl);
            Assert.Equal("sender@example.test", settings.SenderEmail);
            Assert.Equal("Test sender", settings.SenderName);
            Assert.False(string.IsNullOrWhiteSpace(settings.Password));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}