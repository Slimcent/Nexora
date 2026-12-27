using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using Nexora.BackgroundTasks.Interfaces;
using Nexora.Data.Context;
using Nexora.Data.Interfaces;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Configurations;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Results;
using Shared.Application.BackgroundTasks;
using Shared.Application.Extensions;
using Shared.Application.Interfaces;
using Shared.Application.Services;
using Xunit;

namespace Nexora.IntegrationTests.Shared.Application.Services;

public class EmailServiceTests
{
    [Fact]
    public async Task QueuesRecoveryAndChangeEmailAndSendsOnlyToStoredRecipients()
    {
        using SqliteTestDatabase database = new();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSharedServices(new ConfigurationBuilder().Build());
        services.AddScoped<NexoraDbContext>(_ => database.CreateContext());
        services.AddIdentityCore<ApplicationUser>().AddRoles<ApplicationRole>().AddEntityFrameworkStores<NexoraDbContext>().AddDefaultTokenProviders();
        TestQueue queue = new();
        TestCurrentUser caller = new();
        services.AddSingleton<IBackgroundTaskQueue>(queue);
        services.AddSingleton<ICurrentUser>(caller);
        services.AddSingleton(new EmailSettings { SenderName = "Nexora", SenderEmail = "sender@example.test", AppUrl = "https://app.example.test" });
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IServiceProvider scoped = scope.ServiceProvider;
        UserManager<ApplicationUser> users = scoped.GetRequiredService<UserManager<ApplicationUser>>();
        NexoraDbContext context = scoped.GetRequiredService<NexoraDbContext>();
        long type = await context.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.CustomerCode).Select(x => x.Id).SingleAsync();
        const string email = "account@example.test";
        const string recovery = "recovery@example.test";
        ApplicationUser account = new() { Email = email, UserName = email, RecoveryEmail = recovery, UserTypeId = type };
        Assert.True((await users.CreateAsync(account, "Initial!234")).Succeeded);


        RecordingEmailService mail = new(scoped.GetRequiredService<IServiceFactory>());
        Result<string> known = await mail.SendResetPasswordEmail(email);
        Result<string> missing = await mail.SendResetPasswordEmail("missing@example.test");
        Assert.True(known.IsSuccess);
        Assert.Equal(known.Value, missing.Value);
        ChangeEmailRequest change = new() { NewEmail = "new@example.test" };
        Assert.Equal(Nexora.Models.Enums.ResultStatus.Unauthorized, (await mail.SendChangeEmail(change)).Status);
        caller.UserId = account.Id;
        Assert.Equal(Nexora.Models.Enums.ResultStatus.ValidationError, (await mail.SendChangeEmail(new ChangeEmailRequest { NewEmail = email })).Status);
        Assert.Empty(queue.Requests.OfType<SendChangeEmailRequest>());
        Assert.True((await mail.SendChangeEmail(change)).IsSuccess);

        SendResetPasswordEmailTask resetTask = new(mail);
        foreach (SendResetPasswordEmailRequest request in queue.Requests.OfType<SendResetPasswordEmailRequest>())
        {
            await resetTask.ExecuteAsync(request);
        }

        SendChangeEmailTask changeTask = new(mail);
        await changeTask.ExecuteAsync(Assert.Single(queue.Requests.OfType<SendChangeEmailRequest>()));
        Assert.Collection(mail.Messages,
            x =>
            {
                Assert.Equal(email, Assert.Single(x.To.Mailboxes).Address);
                Assert.Contains("/reset_password?", x.HtmlBody);
            },
            x =>
            {
                Assert.Equal(recovery, Assert.Single(x.To.Mailboxes).Address);
                Assert.Contains("/change_email?", x.HtmlBody);
            });
    }

    [Fact]
    public async Task InvitationJobRendersTheOfferAndUtcExpiration()
    {
        using SqliteTestDatabase database = new();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSharedServices(new ConfigurationBuilder().Build());
        services.AddScoped<NexoraDbContext>(_ => database.CreateContext());
        services.AddIdentityCore<ApplicationUser>().AddRoles<ApplicationRole>().AddEntityFrameworkStores<NexoraDbContext>();
        services.AddSingleton(new EmailSettings { SenderName = "Nexora", SenderEmail = "sender@example.test", AppUrl = "https://app.example.test" });
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        RecordingEmailService mail = new(scope.ServiceProvider.GetRequiredService<IServiceFactory>());
        SendOrganisationInvitationEmailTask task = new(mail);
        OrganisationInvitationEmailRequest request = new()
        {
            InvitationId = Guid.NewGuid().ToString("D"),
            Email = "invitee@example.test",
            OrganisationName = "Alpha & Beta",
            RoleName = "member",
            Token = "controlled-job-token",
            ExpiresAt = new DateTimeOffset(2026, 12, 21, 17, 15, 0, TimeSpan.FromHours(2))
        };

        await task.ExecuteAsync(request);

        MimeMessage message = Assert.Single(mail.Messages);
        Assert.Equal(request.Email, Assert.Single(message.To.Mailboxes).Address);
        Assert.Contains("Alpha &amp; Beta", message.HtmlBody);
        Assert.Contains("member", message.HtmlBody);
        Assert.Contains("21-12-2026 15:15 UTC", message.HtmlBody);
        Assert.Contains("/organisation_invitation?q=", message.HtmlBody);
        Assert.Contains("View Invitation", message.HtmlBody);
        Assert.DoesNotContain(request.Token, message.HtmlBody);
    }

    private sealed class RecordingEmailService(IServiceFactory factory) : EmailService(factory)
    {
        public List<MimeMessage> Messages { get; } = [];

        protected override Task SendEmail(EmailDataRequest request)
        {
            Messages.Add(Assert.IsType<MimeMessage>(request.MessageBody));
            return Task.CompletedTask;
        }
    }

    private sealed class TestCurrentUser : ICurrentUser
    {
        public string? UserId { get; set; }
        public string? Username => null;
        public bool IsAuthenticated => UserId is not null;
    }

    private sealed class TestQueue : IBackgroundTaskQueue
    {
        public List<object> Requests { get; } = [];

        public string Enqueue<TTask, TRequest>(TRequest request) where TTask : class, IBackgroundTask<TRequest>
        {
            Requests.Add(Assert.IsAssignableFrom<object>(request));
            return Guid.NewGuid().ToString();
        }

        public IReadOnlyCollection<string> EnqueueRange<TTask, TRequest>(IEnumerable<TRequest> requests) where TTask : class, IBackgroundTask<TRequest> =>
            requests.Select(Enqueue<TTask, TRequest>).ToArray();
    }
}