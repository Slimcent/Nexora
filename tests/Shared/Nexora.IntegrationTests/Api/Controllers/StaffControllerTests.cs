using static Nexora.IntegrationTests.Api.Controllers.OrganisationControllerTests;
using Nexora.Models.Pagination;
using System.Data.Common;
using System.Security.Claims;
using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Nexora.Data.Interfaces;
using Nexora.Models.Configurations;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Entities.QRManager;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Enums;
using Nexora.Models.Results;
using SqlServerTheory = Nexora.IntegrationTests.Data.SeedData.SqlServerSeedApplicationDataTests.SqlServerTheoryAttribute;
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

public class StaffControllerTests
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
            await ClaimsControllerTests.Authenticate(app, client, admin);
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
        await ClaimsControllerTests.Authenticate(app, client, admin);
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
        ApplicationUser admin = await ClaimsControllerTests.AddUser(database, "staff-creator", SeedingConstants.UserTypes.StaffCode);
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

    [Theory]
    [InlineData("omitted")]
    [InlineData("explicit null")]
    [InlineData("create")]
    [InlineData("update")]
    public async Task StaffUpdatePreservesIdentityAndAppliesOptionalAddress(string scenario)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser caller, Staff staff, Gender gender) = await SeedStaff(setup, scenario != "create");
        string? addressId = staff.User.Address?.Id;
        string roleId = Assert.Single(staff.User.UserRoles).RoleId;
        OrganisationControllerTests.RecordingQueue queue = new();
        await using WebApplication app = CreateApp(fixture, queue);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await ClaimsControllerTests.Authenticate(app, client, caller);

        Dictionary<string, object?> request = new()
        {
            ["staffId"] = staff.Id, ["firstName"] = " Revised ", ["lastName"] = " Name ", ["genderId"] = gender.Id, ["jobTitle"] = " Lead "
        };
        if (scenario == "explicit null")
        {
            request["address"] = null;
            request["jobTitle"] = null;
        }
        else if (scenario is "create" or "update")
        {
            request["address"] = new { houseNumber = " 26A ", city = " New City ", addressLine2 = (string?)null };
        }

        using HttpResponseMessage response = await client.PatchAsJsonAsync(StaffUrl, request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(staff.Id, (await response.Content.ReadFromJsonAsync<SuccessResponse<string>>())?.Data);

        await using NexoraDbContext reader = fixture.CreateContext();
        Staff updated = await reader.Staff.Include(x => x.User).ThenInclude(x => x.Address).Include(x => x.User.UserRoles).SingleAsync();
        Assert.Equal(staff.Id, updated.Id);
        Assert.Equal(staff.UserId, updated.UserId);
        Assert.Equal(staff.User.UserName, updated.User.UserName);
        Assert.Equal(staff.User.Email, updated.User.Email);
        Assert.Equal(staff.User.PasswordHash, updated.User.PasswordHash);
        Assert.Equal(staff.User.SecurityStamp, updated.User.SecurityStamp);
        Assert.Equal(staff.User.ConcurrencyStamp, updated.User.ConcurrencyStamp);
        Assert.Equal(roleId, Assert.Single(updated.User.UserRoles).RoleId);
        Assert.Equal("Revised", updated.User.FirstName);
        Assert.Equal("Name", updated.User.LastName);
        Assert.Equal(gender.Id, updated.User.GenderId);
        Assert.Equal(scenario == "explicit null" ? null : "Lead", updated.JobTitle);

        Address address = Assert.IsType<Address>(updated.User.Address);
        Assert.Equal(staff.UserId, address.UserId);
        Assert.Equal(1, await reader.Addresses.CountAsync());
        if (addressId is not null)
        {
            Assert.Equal(addressId, address.Id);
            Assert.Equal("Original Street", address.Street);
        }

        Assert.Equal(scenario is "create" or "update" ? "26A" : "10", address.HouseNumber);
        Assert.Equal(scenario is "create" or "update" ? "New City" : "Original City", address.City);
        Assert.Equal(scenario is "create" or "update" ? null : "Suite 2", address.AddressLine2);
        Assert.Equal(0, queue.Enqueued);
    }

    [Theory]
    [InlineData("invalid address", HttpStatusCode.BadRequest)]
    [InlineData("missing gender", HttpStatusCode.BadRequest)]
    [InlineData("inactive gender", HttpStatusCode.BadRequest)]
    [InlineData("missing staff", HttpStatusCode.NotFound)]
    [InlineData("missing permission", HttpStatusCode.Forbidden)]
    [InlineData("anonymous", HttpStatusCode.Unauthorized)]
    public async Task StaffUpdateRejectsInvalidOrUnauthorisedRequests(string scenario, HttpStatusCode expected)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser caller, Staff staff, Gender gender) = await SeedStaff(setup, withAddress: true);
        if (scenario == "inactive gender")
        {
            await setup.Genders.Where(x => x.Id == gender.Id).ExecuteUpdateAsync(x => x.SetProperty(g => g.Active, false));
        }
        if (scenario == "missing permission")
        {
            await setup.UserClaims.Where(x => x.UserId == caller.Id).ExecuteDeleteAsync();
        }

        OrganisationControllerTests.RecordingQueue queue = new();
        await using WebApplication app = CreateApp(fixture, queue);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        if (scenario != "anonymous")
        {
            await ClaimsControllerTests.Authenticate(app, client, caller);
        }

        using HttpResponseMessage response = await client.PatchAsJsonAsync(StaffUrl, new
        {
            staffId = scenario == "missing staff" ? Guid.NewGuid().ToString() : staff.Id,
            firstName = "Changed",
            genderId = scenario == "missing gender" ? gender.Id + 100 : gender.Id,
            address = new { houseNumber = scenario == "invalid address" ? new string('1', 21) : "12" }
        });
        Assert.Equal(expected, response.StatusCode);

        await using NexoraDbContext reader = fixture.CreateContext();
        Assert.Equal(staff.User.FirstName, await reader.Users.Where(x => x.Id == staff.UserId).Select(x => x.FirstName).SingleAsync());
        Assert.Equal("10", (await reader.Addresses.SingleAsync()).HouseNumber);
        Assert.Equal(0, queue.Enqueued);
    }

    [Fact]
    public async Task StaffStatusTogglePreservesIdentityRoleAndAddress()
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser admin, Staff staff, _) = await SeedStaff(setup, withAddress: true);
        GrantPlatformPermission(setup, admin, "toggle-staff-status");
        ApplicationUserClaim personalClaim = new() { ClaimType = "test-profile", ClaimValue = "example" };
        RefreshToken refreshToken = new() { TokenFamilyId = Guid.NewGuid().ToString(), TokenHash = new byte[32], CreatedAt = DateTimeOffset.UtcNow, ExpiresAt = DateTimeOffset.UtcNow.AddDays(1) };
        staff.User.Claims.Add(personalClaim);
        staff.User.RefreshTokens.Add(refreshToken);
        await setup.SaveChangesAsync();
        OrganisationControllerTests.RecordingQueue queue = new();
        await using WebApplication app = CreateApp(fixture, queue);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await ClaimsControllerTests.Authenticate(app, client, admin);
        ToggleStaffStatusRequest request = new() { StaffId = staff.Id };

        foreach (bool active in new[] { false, true })
        {
            using HttpResponseMessage response = await client.PatchAsJsonAsync("/api/staff/toggle-staff-status", request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(staff.Id, (await response.Content.ReadFromJsonAsync<SuccessResponse<string>>())?.Data);
            await using NexoraDbContext reader = fixture.CreateContext();
            Staff stored = await reader.Staff.Include(x => x.User).ThenInclude(x => x.Address).Include(x => x.User.UserRoles).SingleAsync();
            Assert.Equal(active, stored.Active);
            Assert.Equal(staff.Id, stored.Id);
            Assert.Equal(staff.JobTitle, stored.JobTitle);
            Assert.Equal(staff.UserId, stored.UserId);
            Assert.Equal(staff.User.Active, stored.User.Active);
            Assert.Equal(staff.User.FirstName, stored.User.FirstName);
            Assert.Equal(staff.User.LockoutEnabled, stored.User.LockoutEnabled);
            Assert.Equal(staff.User.LockoutEnd, stored.User.LockoutEnd);
            Assert.Equal(staff.User.SecurityStamp, stored.User.SecurityStamp);
            Assert.Equal(staff.User.PasswordHash, stored.User.PasswordHash);
            Assert.Equal(Assert.Single(staff.User.UserRoles).RoleId, Assert.Single(stored.User.UserRoles).RoleId);
            Assert.Equal(staff.User.Address?.Id, stored.User.Address?.Id);
            Assert.Equal(staff.User.Address?.HouseNumber, stored.User.Address?.HouseNumber);
            ApplicationUserClaim storedClaim = await reader.UserClaims.SingleAsync(x => x.UserId == staff.UserId);
            Assert.Equal(personalClaim.Id, storedClaim.Id);
            Assert.Equal(personalClaim.ClaimValue, storedClaim.ClaimValue);
            RefreshToken storedToken = await reader.RefreshTokens.SingleAsync(x => x.UserId == staff.UserId);
            Assert.Equal(refreshToken.Id, storedToken.Id);
            Assert.Equal(refreshToken.ExpiresAt, storedToken.ExpiresAt);
            Assert.Null(storedToken.RevokedAt);
        }

        Assert.Equal(0, queue.Enqueued);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StaffReadUsesUserIdAndReturnsOnlyProfileFields(bool withAddress)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser admin, Staff staff, _) = await SeedStaff(setup, withAddress);
        await using WebApplication app = CreateApp(fixture, new OrganisationControllerTests.RecordingQueue());
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        string url = $"/api/staff/get-staff?userId={staff.UserId}";
        using HttpResponseMessage anonymous = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        await ClaimsControllerTests.Authenticate(app, client, admin);
        using HttpResponseMessage forbidden = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        GrantPlatformPermission(setup, admin, "get-staff");
        await setup.SaveChangesAsync();

        using HttpResponseMessage response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        string body = await response.Content.ReadAsStringAsync();
        foreach (string secret in new[] { "passwordHash", "securityStamp", "refreshTokens", "concurrencyStamp" })
        {
            Assert.DoesNotContain(secret, body, StringComparison.OrdinalIgnoreCase);
        }
        StaffDetailsResponse result = Assert.IsType<StaffDetailsResponse>((await response.Content.ReadFromJsonAsync<SuccessResponse<StaffDetailsResponse>>())?.Data);
        Assert.Equal(staff.Id, result.StaffId);
        Assert.Equal(staff.UserId, result.UserId);
        Assert.Equal(staff.User.FirstName, result.FirstName);
        Assert.Equal(staff.User.LastName, result.LastName);
        Assert.Equal(staff.User.Email, result.Email);
        Assert.Equal(staff.JobTitle, result.JobTitle);
        Assert.Equal(staff.Active, result.StaffActive);
        Assert.Equal(staff.User.Active, result.UserActive);
        Assert.Equal(SeedingConstants.UserTypes.StaffCode, result.UserType);
        Assert.Equal(staff.User.Gender?.Name, result.Gender);
        Assert.Equal(withAddress ? "10" : null, result.Address?.HouseNumber);
        Assert.Equal(SeedingConstants.Roles.SupportCode, Assert.Single(result.PlatformRoles).Code);
        using HttpResponseMessage missing = await client.GetAsync($"/api/staff/get-staff?userId={staff.Id}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using HttpResponseMessage invalid = await client.GetAsync("/api/staff/get-staff?userId=invalid");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Theory]
    [InlineData("create-staffs", "POST")]
    [InlineData("get-staffs", "GET")]
    [InlineData("get-staff-statistics", "GET")]
    public async Task StaffAdministrationRequiresPlatformPermissionAndProcessesAuthorizedRequests(string operation, string method)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser actor, CreateStaffRequest first) = await PrepareRequest(setup);
        CreateStaffRequest second = NewRequest();
        second.Email = "second-staff@example.test";
        second.RoleId = first.RoleId;
        second.GenderId = first.GenderId;
        second.UserTypeId = first.UserTypeId;
        ApplicationUser customer = await ClaimsControllerTests.AddUser(setup, "staff-organisation-operator");
        OrganisationMembership membership = new() { Organisation = new Organisation { Name = "Staff boundary" }, User = customer, IsCurrent = true };
        ApplicationRole owner = await setup.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
        setup.UserRoles.Add(new ApplicationUserRole { User = customer, Role = owner, OrganisationMembership = membership });
        setup.UserClaims.Add(new ApplicationUserClaim { User = customer, OrganisationMembership = membership, ClaimType = "permission", ClaimValue = operation });
        await setup.SaveChangesAsync();

        MethodInfo action = Assert.Single(typeof(StaffController).GetMethods(),
            x => x.GetCustomAttribute<Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute>()?.Name == operation);
        Assert.Equal(AuthorizationScope.Platform, action.GetCustomAttribute<global::Shared.Application.Infrastructures.Authorization.AuthorizationScopeAttribute>()?.Scope);
        RecordingQueue queue = new();
        WebApplicationBuilder builder = CreateBuilder();
        builder.Services.AddScoped<NexoraDbContext>(_ => fixture.CreateContext());
        builder.Services.AddSingleton<IBackgroundTaskQueue>(queue);
        await using WebApplication app = builder.Build();
        MapEndpoints(app);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        string url = $"/api/staff/{operation}";
        async Task<HttpResponseMessage> Send() => method == "POST"
            ? await client.PostAsJsonAsync(url, new[] { first, second }) : await client.GetAsync(url);

        using HttpResponseMessage anonymous = await Send();
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        await ClaimsControllerTests.Authenticate(app, client, customer, membership.OrganisationId);
        using HttpResponseMessage organisationDenied = await Send();
        Assert.Equal(HttpStatusCode.Forbidden, organisationDenied.StatusCode);
        await ClaimsControllerTests.Authenticate(app, client, actor);
        using HttpResponseMessage missingGrant = await Send();
        Assert.Equal(HttpStatusCode.Forbidden, missingGrant.StatusCode);

        setup.UserClaims.Add(new ApplicationUserClaim { User = actor, ClaimType = "permission", ClaimValue = operation });
        UserClaimBlacklist blacklist = new() { UserId = actor.Id, Claim = operation };
        setup.UserClaimBlacklist.Add(blacklist);
        await setup.SaveChangesAsync();
        using HttpResponseMessage blacklisted = await Send();
        Assert.Equal(HttpStatusCode.Forbidden, blacklisted.StatusCode);
        setup.UserClaimBlacklist.Remove(blacklist);
        actor.Active = false;
        await setup.SaveChangesAsync();
        using HttpResponseMessage inactive = await Send();
        Assert.Equal(HttpStatusCode.Forbidden, inactive.StatusCode);
        actor.Active = true;
        await setup.SaveChangesAsync();

        using HttpResponseMessage response = await Send();
        Assert.Equal(method == "POST" ? HttpStatusCode.Created : HttpStatusCode.OK, response.StatusCode);
        using System.Text.Json.JsonDocument json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        System.Text.Json.JsonElement data = json.RootElement.GetProperty("data");
        if (method == "POST")
        {
            await AssertStored(setup, first);
            await AssertStored(setup, second);
            Assert.Equal(2, queue.Requests.Count);
            Assert.Equal("2 staff members were created successfully.", data.GetString());
        }
        else if (operation == "get-staffs")
        {
            Assert.Empty(data.GetProperty("items").EnumerateArray());
        }
        else
        {
            Assert.Equal(0, data.GetProperty("totalStaff").GetInt64());
        }
    }

    [Theory]
    [InlineData("null", HttpStatusCode.BadRequest)]
    [InlineData("empty", HttpStatusCode.BadRequest)]
    [InlineData("null item", HttpStatusCode.BadRequest)]
    [InlineData("invalid role", HttpStatusCode.BadRequest)]
    [InlineData("missing role", HttpStatusCode.NotFound)]
    [InlineData("inactive role", HttpStatusCode.BadRequest)]
    [InlineData("inactive role type", HttpStatusCode.BadRequest)]
    [InlineData("organisation role", HttpStatusCode.BadRequest)]
    [InlineData("protected role", HttpStatusCode.BadRequest)]
    [InlineData("customer user type", HttpStatusCode.BadRequest)]
    [InlineData("duplicate email", HttpStatusCode.Conflict)]
    public async Task CreateStaffsRejectsInvalidBatchesWithoutUsersEmailsOrSuccessfulAudits(string scenario, HttpStatusCode expected)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser actor, CreateStaffRequest first) = await PrepareRequest(setup);
        CreateStaffRequest second = NewRequest();
        second.Email = "later-account@example.test";
        second.RoleId = first.RoleId;
        second.GenderId = first.GenderId;
        second.UserTypeId = first.UserTypeId;
        switch (scenario)
        {
            case "invalid role": second.RoleId = "bad-guid"; break;
            case "missing role": second.RoleId = Guid.NewGuid().ToString(); break;
            case "inactive role":
                await setup.Roles.Where(x => x.Id == first.RoleId).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Active, false));
                break;
            case "inactive role type":
                long id = await setup.Roles.Where(x => x.Id == first.RoleId).Select(x => x.RoleTypeId).SingleAsync();
                await setup.RoleTypes.Where(x => x.Id == id).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Active, false));
                break;
            case "organisation role": second.RoleId = await setup.Roles.Where(x => x.Code == SeedingConstants.Roles.OwnerCode).Select(x => x.Id).SingleAsync(); break;
            case "protected role": second.RoleId = await setup.Roles.Where(x => x.Code == SeedingConstants.Roles.SuperAdminCode).Select(x => x.Id).SingleAsync(); break;
            case "customer user type": second.UserTypeId = checked((int)await setup.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.CustomerCode).Select(x => x.Id).SingleAsync()); break;
            case "duplicate email": second.Email = first.Email.ToUpperInvariant(); break;
        }

        setup.UserClaims.Add(new ApplicationUserClaim { User = actor, ClaimType = "permission", ClaimValue = "create-staffs" });
        await setup.SaveChangesAsync();
        int auditsBefore = await setup.AuditTrails.CountAsync();
        RecordingQueue queue = new();
        WebApplicationBuilder builder = CreateBuilder();
        builder.Services.AddSingleton<IBackgroundTaskQueue>(queue);
        builder.Services.AddScoped<NexoraDbContext>(_ => fixture.CreateContext());
        await using WebApplication app = builder.Build();
        MapEndpoints(app);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await ClaimsControllerTests.Authenticate(app, client, actor);
        string payload = scenario switch
        {
            "null" => "null",
            "empty" => "[]",
            "null item" => "[null]",
            _ => System.Text.Json.JsonSerializer.Serialize(new[] { first, second })
        };
        using StringContent content = new(payload, System.Text.Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await client.PostAsync("/api/staff/create-staffs", content);
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(1, await setup.Users.CountAsync());
        Assert.False(await setup.Staff.AnyAsync());
        Assert.False(await setup.UserRoles.AnyAsync());
        Assert.Equal(auditsBefore, await setup.AuditTrails.CountAsync());
        Assert.Empty(queue.Requests);
    }
}