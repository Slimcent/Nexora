using System.Net;
using System.Net.Http.Json;
using AutoMapper;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Api.Controllers;
using Nexora.Api.Extensions;
using Nexora.BackgroundTasks.Configuration;
using Nexora.BackgroundTasks.Interfaces;
using Nexora.Data.Context;
using Nexora.Data.DependencyInjection;
using Nexora.Data.SeedData;
using Nexora.IntegrationTests.Data.Context;
using Nexora.IntegrationTests.Shared.Application.Infrastructures.Authorization;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Entities.Identity;
using Shared.Application.Interfaces;
using Shared.Application.Services;
using Xunit;
using SqlServerFact = Nexora.IntegrationTests.Data.SeedData.SqlServerSeedApplicationDataTests.SqlServerFactAttribute;

namespace Nexora.IntegrationTests.Api.Controllers;

public class StaffCreationTests
{
    [SqlServerFact]
    public async Task StaffHttpRequestCommitsBeforeHangfireDeliversThroughScopedEmailService()
    {
        SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable(SqlServerFact.ConnectionSetting))
        {
            InitialCatalog = $"NexoraStaffTests_{Guid.NewGuid():N}",
            MultipleActiveResultSets = false
        };

        DbContextOptions<NexoraDbContext> options = new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using NexoraDbContext database = new(options);
        try
        {
            await database.Database.MigrateAsync();
            await SeedApplicationData.EnsurePopulated(database);
            (ApplicationUser admin, CreateStaffRequest request) = await PrepareRequest(database);

            WebApplicationBuilder builder = CreateBuilder();
            builder.Configuration["ConnectionStrings:Nexora"] = connection.ConnectionString;
            builder.Configuration["BackgroundTasks:QueuePollIntervalSeconds"] = "1";
            builder.Services.AddBackgroundTasks(builder.Configuration);
            DeliveryProbe delivery = new();
            builder.Services.AddSingleton(delivery);
            builder.Services.AddScoped<IEmailService, RecordingEmailService>();

            await using WebApplication app = builder.Build();
            MapEndpoints(app);
            await app.StartAsync();
            using HttpClient client = app.GetTestClient();
            await RoleClaimsApiTests.Authenticate(app, client, admin);
            Task<HttpResponseMessage> first = client.PostAsJsonAsync("/api/staff/create-staff", request);
            Task<HttpResponseMessage> second = client.PostAsJsonAsync("/api/staff/create-staff", request);
            using HttpResponseMessage firstResponse = await first.WaitAsync(TimeSpan.FromSeconds(30));
            using HttpResponseMessage secondResponse = await second.WaitAsync(TimeSpan.FromSeconds(30));
            HttpStatusCode[] responses = [firstResponse.StatusCode, secondResponse.StatusCode];
            Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }, responses.Order());

            delivery.AllowDelivery.TrySetResult();
            MimeKit.MimeMessage message = await delivery.Message.Task.WaitAsync(TimeSpan.FromSeconds(45));
            Assert.Equal(2, delivery.Attempts);
            string html = Assert.IsType<string>(message.HtmlBody);
            Assert.Contains("Hello &lt;Staff&gt;", html);
            Assert.Contains("https://app.example.test/user_create?", html);
            Assert.DoesNotContain(request.Password, html);
            string decoded = WebUtility.HtmlDecode(html);
            string link = System.Text.RegularExpressions.Regex.Match(decoded, """https://app\.example\.test/user_create\?[^"]+""").Value;
            Dictionary<string, Microsoft.Extensions.Primitives.StringValues> query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri(link).Query);
            string email = global::Shared.Application.Infrastructures.MessageEncoder.DecodeString(query["q"].ToString());
            string confirmation = global::Shared.Application.Infrastructures.MessageEncoder.DecodeString(query["w"].ToString());
            string reset = global::Shared.Application.Infrastructures.MessageEncoder.DecodeString(query["e"].ToString());
            Assert.Equal(request.Email, email);

            await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
            UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            ApplicationUser user = Assert.IsType<ApplicationUser>(await users.FindByEmailAsync(request.Email));
            Assert.True(await users.VerifyUserTokenAsync(user, users.Options.Tokens.EmailConfirmationTokenProvider, UserManager<ApplicationUser>.ConfirmEmailTokenPurpose, confirmation));
            Assert.True(await users.VerifyUserTokenAsync(user, users.Options.Tokens.PasswordResetTokenProvider, UserManager<ApplicationUser>.ResetPasswordTokenPurpose, reset));
            Assert.True(await users.CheckPasswordAsync(user, request.Password));
            await AssertStored(database, request);
        }
        finally
        {
            await database.Database.EnsureDeletedAsync();
        }
    }

    [Theory]
    [InlineData("invalid gender", HttpStatusCode.BadRequest)]
    [InlineData("invalid user type", HttpStatusCode.BadRequest)]
    [InlineData("missing role", HttpStatusCode.NotFound)]
    [InlineData("inactive role", HttpStatusCode.BadRequest)]
    [InlineData("inactive role type", HttpStatusCode.BadRequest)]
    [InlineData("organisation role", HttpStatusCode.BadRequest)]
    [InlineData("customer user type", HttpStatusCode.BadRequest)]
    [InlineData("invalid password", HttpStatusCode.BadRequest)]
    [InlineData("malformed email", HttpStatusCode.BadRequest)]
    [InlineData("protected role", HttpStatusCode.BadRequest)]
    [InlineData("duplicate email", HttpStatusCode.Conflict)]
    public async Task InvalidStaffCreationDoesNotPersistOrQueue(string scenario, HttpStatusCode status)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext database = fixture.CreateContext();
        (ApplicationUser admin, CreateStaffRequest request) = await PrepareRequest(database);
        switch (scenario)
        {
            case "invalid gender": request.GenderId = int.MaxValue; break;
            case "invalid user type": request.UserTypeId = int.MaxValue; break;
            case "missing role": request.RoleId = Guid.NewGuid().ToString(); break;
            case "inactive role":
                await database.Roles.Where(x => x.Id == request.RoleId).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Active, false));
                break;
            case "inactive role type":
                long roleTypeId = await database.Roles.Where(x => x.Id == request.RoleId).Select(x => x.RoleTypeId).SingleAsync();
                await database.RoleTypes.Where(x => x.Id == roleTypeId).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Active, false));
                break;
            case "organisation role":
                request.RoleId = await database.Roles.Where(x => x.Code == SeedingConstants.Roles.OwnerCode).Select(x => x.Id).SingleAsync();
                break;
            case "customer user type":
                request.UserTypeId = checked((int)await database.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.CustomerCode).Select(x => x.Id).SingleAsync());
                break;
            case "invalid password": request.Password = "weak"; break;
            case "malformed email": request.Email = "invalid"; break;
            case "protected role": request.RoleId = await database.Roles.Where(x => x.Code == SeedingConstants.Roles.SuperAdminCode).Select(x => x.Id).SingleAsync(); break;
            case "duplicate email":
                request.Email = admin.Email!;
                admin.NormalizedEmail = admin.Email!.ToUpperInvariant();
                await database.SaveChangesAsync();
                break;
        }

        WebApplicationBuilder builder = CreateBuilder();
        builder.Services.AddScoped<NexoraDbContext>(_ => fixture.CreateContext());
        if (scenario is "missing role" or "inactive role" or "inactive role type" or "organisation role" or "protected role")
        {
            builder.Services.AddScoped<IUserService>(_ => throw new InvalidOperationException("The Staff guard must reject the role before resolving UserService."));
        }

        RecordingQueue queue = new();
        builder.Services.AddSingleton<IBackgroundTaskQueue>(queue);

        await using WebApplication app = builder.Build();
        MapEndpoints(app);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await RoleClaimsApiTests.Authenticate(app, client, admin);
        using HttpResponseMessage response = await client.PostAsJsonAsync("/api/staff/create-staff", request);
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(1, await database.Users.CountAsync());
        Assert.Empty(await database.Staff.ToListAsync());
        Assert.Empty(await database.UserRoles.ToListAsync());
        Assert.Empty(queue.Requests);
    }

    [Fact]
    public async Task FailedStaffInsertRollsBackIdentityUserRoleAndEmailEnqueue()
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext database = fixture.CreateContext();
        (_, CreateStaffRequest request) = await PrepareRequest(database);
        await database.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER reject_test_staff BEFORE INSERT ON Staff
            BEGIN SELECT RAISE(ABORT, 'Controlled staff persistence failure'); END;
            """);

        WebApplicationBuilder builder = CreateBuilder();
        builder.Services.AddScoped<NexoraDbContext>(_ => fixture.CreateContext());
        RecordingQueue queue = new();
        builder.Services.AddSingleton<IBackgroundTaskQueue>(queue);
        await using WebApplication app = builder.Build();
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        StaffService staff = scope.ServiceProvider.GetRequiredService<StaffService>();

        await Assert.ThrowsAsync<DbUpdateException>(() => staff.CreateStaff(request));

        Assert.False(await database.Users.AnyAsync(x => x.Email == request.Email));
        Assert.Empty(await database.Staff.ToListAsync());
        Assert.Empty(await database.UserRoles.ToListAsync());
        Assert.Empty(queue.Requests);
    }

    [Fact]
    public async Task StaffMappingAndValidationUseRegisteredProfilesAndValidators()
    {
        WebApplicationBuilder builder = CreateBuilder();
        await using WebApplication app = builder.Build();
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IMapper mapper = scope.ServiceProvider.GetRequiredService<IMapper>();
        mapper.ConfigurationProvider.AssertConfigurationIsValid();
        IValidator<CreateStaffRequest> validator = scope.ServiceProvider.GetRequiredService<IValidator<CreateStaffRequest>>();
        CreateStaffRequest request = NewRequest();
        Assert.True((await validator.ValidateAsync(request)).IsValid);
        ApplicationUser user = mapper.Map<ApplicationUser>(request);
        Assert.Equal(request.Email, user.UserName);
        Assert.Null(user.PasswordHash);
        Assert.Null(user.Address);
        Assert.NotEmpty(mapper.Map<Staff>(request).Id);
        CreateUserEmailRequest email = mapper.Map<CreateUserEmailRequest>(user);
        Assert.Equal(user.Id, email.UserId);
        Assert.Equal(user.Email, email.Email);
        Assert.Null(email.ResetPasswordToken);
        Assert.Null(email.EmailConfirmationToken);
        request.RoleId = "bad-guid";
        request.GenderId = 0;
        request.FirstName = new string('x', 101);
        Assert.Equal(3, (await validator.ValidateAsync(request)).Errors.Count);
    }

    private static WebApplicationBuilder CreateBuilder()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(JwtTestConfiguration.Values());
        builder.Services.AddNexoraData().AddNexoraApi(builder.Configuration);
        builder.Services.AddControllers().AddApplicationPart(typeof(StaffController).Assembly);
        return builder;
    }

    private static void MapEndpoints(WebApplication app)
    {
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
    }

    private static async Task<(ApplicationUser, CreateStaffRequest)> PrepareRequest(NexoraDbContext database)
    {
        ApplicationUser admin = await RoleClaimsApiTests.AddUser(database, "staff-creator", SeedingConstants.UserTypes.StaffCode);
        database.UserClaims.Add(new ApplicationUserClaim
        {
            UserId = admin.Id,
            ClaimType = SeedingConstants.Administration.ClaimType,
            ClaimValue = "create-staff"
        });
        if (!await database.Genders.AnyAsync())
        {
            database.Genders.Add(new Gender { Code = "TEST", Name = "Test" });
        }

        ApplicationRole role = new()
        {
            Name = "Test staff",
            NormalizedName = "TEST STAFF",
            Code = "TEST_STAFF",
            RoleTypeId = await database.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync()
        };
        database.Roles.Add(role);
        await database.SaveChangesAsync();

        CreateStaffRequest request = NewRequest();
        request.RoleId = role.Id;
        request.GenderId = checked((int)await database.Genders.Select(x => x.Id).FirstAsync());
        request.UserTypeId = checked((int)await database.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.StaffCode).Select(x => x.Id).SingleAsync());
        return (admin, request);
    }

    private static CreateStaffRequest NewRequest() => new()
    {
        FirstName = "<Staff>",
        LastName = "Member",
        Email = "new-staff@example.test",
        PhoneNumber = "123456789",
        Password = "Test-Password-8!",
        RoleId = Guid.NewGuid().ToString(),
        GenderId = 1,
        UserTypeId = 1
    };

    private static async Task AssertStored(NexoraDbContext database, CreateStaffRequest request)
    {
        ApplicationUser created = await database.Users.AsNoTracking().Include(x => x.Staff).Include(x => x.Address).Include(x => x.UserRoles)
            .SingleAsync(x => x.Email == request.Email);
        Assert.Equal(created.Id, Assert.IsType<Staff>(created.Staff).UserId);
        Assert.Null(created.Address);
        Assert.Equal(request.RoleId, Assert.Single(created.UserRoles).RoleId);
    }

    private sealed class RecordingQueue : IBackgroundTaskQueue
    {
        public List<CreateUserEmailRequest> Requests { get; } = [];

        public string Enqueue<TTask, TRequest>(TRequest request) where TTask : class, IBackgroundTask<TRequest>
        {
            Requests.Add(Assert.IsType<CreateUserEmailRequest>(request));
            return "test";
        }

        public IReadOnlyCollection<string> EnqueueRange<TTask, TRequest>(IEnumerable<TRequest> requests) where TTask : class, IBackgroundTask<TRequest> =>
            requests.Select(Enqueue<TTask, TRequest>).ToList();
    }

    private sealed class DeliveryProbe
    {
        private int _attempts;
        public int Attempts => Volatile.Read(ref _attempts);
        public int RecordAttempt() => Interlocked.Increment(ref _attempts);

        public TaskCompletionSource AllowDelivery { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<MimeKit.MimeMessage> Message { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class RecordingEmailService(IServiceFactory services, DeliveryProbe delivery, NexoraDbContext database) : EmailService(services)
    {
        protected override async Task SendEmail(EmailDataRequest request)
        {
            MimeKit.MimeMessage message = Assert.IsType<MimeKit.MimeMessage>(request.MessageBody);
            string email = Assert.Single(message.To.Mailboxes).Address;
            bool exists = await database.Staff.AnyAsync(x => x.User.Email == email);
            if (!exists)
            {
                InvalidOperationException exception = new("The job could not observe the committed Staff row.");
                delivery.Message.TrySetException(exception);
                throw exception;
            }

            await delivery.AllowDelivery.Task.WaitAsync(TimeSpan.FromSeconds(35));
            if (delivery.RecordAttempt() == 1)
            {
                throw new MailKit.Net.Smtp.SmtpProtocolException("Controlled transport failure.");
            }

            delivery.Message.TrySetResult(message);
        }
    }
}