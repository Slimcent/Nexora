using SqlServerTheory = Nexora.IntegrationTests.Data.SeedData.SqlServerSeedApplicationDataTests.SqlServerTheoryAttribute;
using Microsoft.Data.SqlClient;
using Nexora.Data.SeedData;
using SqlServerFact = Nexora.IntegrationTests.Data.SeedData.SqlServerSeedApplicationDataTests.SqlServerFactAttribute;
using Microsoft.AspNetCore.Builder;
using Nexora.IntegrationTests.Api.Controllers;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Enums;
using Nexora.Models.Pagination;
using static Nexora.IntegrationTests.Api.Controllers.OrganisationControllerTests;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Data.Context;
using Nexora.Data.Interfaces;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Results;
using Shared.Application.Extensions;
using Shared.Application.Infrastructures;
using Shared.Application.Interfaces;
using Xunit;
using Work = Nexora.Data.UnitOfWork.UnitOfWork;

namespace Nexora.IntegrationTests.Shared.Application.Services;

public class UserServiceTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task VerificationCommitsConfirmationOnlyWhenPasswordResetSucceeds(bool validPassword)
    {
        using SqliteTestDatabase database = new();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSharedServices(new ConfigurationBuilder().Build());
        services.AddScoped<NexoraDbContext>(_ => database.CreateContext());
        services.AddScoped<IUnitOfWork, Work>();
        services.AddIdentityCore<ApplicationUser>().AddRoles<ApplicationRole>().AddEntityFrameworkStores<NexoraDbContext>().AddDefaultTokenProviders();
        await using ServiceProvider provider = services.BuildServiceProvider();
        string userId;

        await using (AsyncServiceScope scope = provider.CreateAsyncScope())
        {
            IServiceProvider scoped = scope.ServiceProvider;
            IUnitOfWork work = scoped.GetRequiredService<IUnitOfWork>();
            UserType userType = Assert.IsType<UserType>(await work.GetRepository<UserType>().GetSingleByAsync(x => x.Code == SeedingConstants.UserTypes.CustomerCode));
            UserManager<ApplicationUser> users = scoped.GetRequiredService<UserManager<ApplicationUser>>();
            ApplicationUser user = new()
            {
                Email = "verification@example.test",
                UserName = "verification@example.test",
                FirstName = "Test",
                LastName = "Account",
                UserTypeId = userType.Id
            };
            Assert.True((await users.CreateAsync(user, "Initial!234")).Succeeded);
            userId = user.Id;

            VerifyAccountRequest request = new()
            {
                Email = MessageEncoder.EncodeString(user.Email),
                EmailConfirmationToken = MessageEncoder.EncodeString(await users.GenerateEmailConfirmationTokenAsync(user)),
                ResetPasswordToken = MessageEncoder.EncodeString(await users.GeneratePasswordResetTokenAsync(user)),
                NewPassword = validPassword ? "Replacement!234" : "bad"
            };

            Result<string> result = await scoped.GetRequiredService<IUserService>().VerifyUser(request);
            Assert.Equal(validPassword, result.IsSuccess);
        }

        await using AsyncServiceScope readScope = provider.CreateAsyncScope();
        UserManager<ApplicationUser> reader = readScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationUser persisted = Assert.IsType<ApplicationUser>(await reader.FindByIdAsync(userId));
        Assert.Equal(validPassword, persisted.EmailConfirmed);
        Assert.True(await reader.CheckPasswordAsync(persisted, validPassword ? "Replacement!234" : "Initial!234"));
    }

    [Fact]
    public async Task ChangeEmailUpdatesIdentityFieldsAndRejectsTokenReuse()
    {
        using SqliteTestDatabase database = new();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSharedServices(new ConfigurationBuilder().Build());
        services.AddScoped<NexoraDbContext>(_ => database.CreateContext());
        services.AddScoped<IUnitOfWork, Work>();
        services.AddIdentityCore<ApplicationUser>(options => options.User.RequireUniqueEmail = true)
            .AddRoles<ApplicationRole>().AddEntityFrameworkStores<NexoraDbContext>().AddDefaultTokenProviders();
        await using ServiceProvider provider = services.BuildServiceProvider();
        const string oldEmail = "original@example.test";
        const string newEmail = "changed@example.test";
        const string recoveryEmail = "recovery@example.test";
        string userId;
        ChangeEmailRequestDto request;

        await using (AsyncServiceScope scope = provider.CreateAsyncScope())
        {
            IServiceProvider scoped = scope.ServiceProvider;
            IUnitOfWork work = scoped.GetRequiredService<IUnitOfWork>();
            UserType userType = Assert.IsType<UserType>(await work.GetRepository<UserType>().GetSingleByAsync(x => x.Code == SeedingConstants.UserTypes.CustomerCode));
            UserManager<ApplicationUser> users = scoped.GetRequiredService<UserManager<ApplicationUser>>();
            ApplicationUser user = new() { Email = oldEmail, UserName = oldEmail, FirstName = "Test", LastName = "Account", UserTypeId = userType.Id };
            Assert.True((await users.CreateAsync(user, "Initial!234")).Succeeded);
            userId = user.Id;

            IUserService accounts = scoped.GetRequiredService<IUserService>();
            Assert.False((await accounts.UpdateRecoveryEmail(userId, oldEmail.ToUpperInvariant())).IsSuccess);
            Assert.True((await accounts.UpdateRecoveryEmail(userId, recoveryEmail)).IsSuccess);

            request = new ChangeEmailRequestDto
            {
                NewEmail = MessageEncoder.EncodeString(newEmail),
                Token = MessageEncoder.EncodeString(await users.GenerateChangeEmailTokenAsync(user, newEmail))
            };
            Assert.True((await accounts.ChangeEmail(userId, request)).IsSuccess);
        }

        await using AsyncServiceScope readScope = provider.CreateAsyncScope();
        UserManager<ApplicationUser> reader = readScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationUser persisted = Assert.IsType<ApplicationUser>(await reader.FindByIdAsync(userId));
        Assert.Equal(newEmail, persisted.Email);
        Assert.Equal(newEmail, persisted.UserName);
        Assert.Equal(reader.NormalizeEmail(newEmail), persisted.NormalizedEmail);
        Assert.Equal(reader.NormalizeName(newEmail), persisted.NormalizedUserName);
        Assert.Equal(recoveryEmail, persisted.RecoveryEmail);
        Assert.False((await readScope.ServiceProvider.GetRequiredService<IUserService>().ChangeEmail(userId, request)).IsSuccess);
    }

    [Fact]
    public async Task BulkCreationRejectsDuplicatesAndRollsBackWhenALaterRoleIsInvalid()
    {
        using SqliteTestDatabase database = new();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSharedServices(new ConfigurationBuilder().Build());
        services.AddScoped<NexoraDbContext>(_ => database.CreateContext());
        services.AddScoped<IUnitOfWork, Work>();
        services.AddIdentityCore<ApplicationUser>(options => options.User.RequireUniqueEmail = true)
            .AddRoles<ApplicationRole>().AddEntityFrameworkStores<NexoraDbContext>().AddDefaultTokenProviders();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        long typeId = await context.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.StaffCode).Select(x => x.Id).SingleAsync();
        string support = await context.Roles.Where(x => x.Code == SeedingConstants.Roles.SupportCode).Select(x => x.Id).SingleAsync();
        string protectedRole = await context.Roles.Where(x => x.Code == SeedingConstants.Roles.SuperAdminCode).Select(x => x.Id).SingleAsync();
        Gender gender = new() { Code = "TEST", Name = "Test" };
        context.Genders.Add(gender);
        await context.SaveChangesAsync();

        CreateUserRequest first = CreateRequest("first@example.test", support, typeId, gender.Id);
        CreateUserRequest repeated = CreateRequest("FIRST@example.test", support, typeId, gender.Id);
        CreateUserRequest invalid = CreateRequest("second@example.test", protectedRole, typeId, gender.Id);
        IUserService users = scope.ServiceProvider.GetRequiredService<IUserService>();

        Assert.False((await users.CreateUsers(new[] { first, repeated }, ConfigureStaff)).IsSuccess);
        Assert.False((await users.CreateUsers(new[] { first, invalid }, ConfigureStaff)).IsSuccess);
        await using NexoraDbContext reader = database.CreateContext();
        Assert.False(await reader.Users.AnyAsync());
        Assert.True((await users.CreateUsers(new[] { first }, ConfigureStaff)).IsSuccess);
        ApplicationUser persisted = await reader.Users.AsNoTracking().Include(x => x.UserRoles).SingleAsync();
        Assert.Equal(first.Email, persisted.Email);
        Assert.Equal(support, Assert.Single(persisted.UserRoles).RoleId);

        static Result<bool> ConfigureStaff(CreateUserRequest request, ApplicationUser user, ApplicationRole role, UserType type)
        {
            if (role.Code == AppConstants.Roles.SuperAdminCode || type.Code != AppConstants.UserTypes.StaffCode)
            {
                return Result<bool>.ValidationError("Invalid Staff role or user type.");
            }

            user.UserRoles.Add(new ApplicationUserRole { RoleId = role.Id });
            user.Staff = new Staff();
            return Result<bool>.Success(true);
        }
    }

    [Fact]
    public async Task GenericSingleAndBulkCreationPersistCustomerAssignmentsWithinTheConfiguredMembership()
    {
        using SqliteTestDatabase database = new();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSharedServices(new ConfigurationBuilder().Build());
        services.AddScoped<NexoraDbContext>(_ => database.CreateContext());
        services.AddScoped<IUnitOfWork, Work>();
        services.AddIdentityCore<ApplicationUser>(options => options.User.RequireUniqueEmail = true)
            .AddRoles<ApplicationRole>().AddEntityFrameworkStores<NexoraDbContext>().AddDefaultTokenProviders();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        Organisation organisation = new() { Name = "Existing customer organisation" };
        Gender gender = new() { Code = "TEST", Name = "Test" };
        context.AddRange(organisation, gender);
        await context.SaveChangesAsync();

        long customerTypeId = await context.UserTypes.Where(x => x.Code == AppConstants.UserTypes.CustomerCode).Select(x => x.Id).SingleAsync();
        string roleId = await context.Roles.Where(x => x.Code == AppConstants.Roles.MemberCode).Select(x => x.Id).SingleAsync();
        CreateUserRequest single = CreateRequest("single-customer@example.test", roleId, customerTypeId, gender.Id);
        single.Password = "StrongCustomer-123!";
        CreateUserRequest first = CreateRequest("bulk-first-customer@example.test", roleId, customerTypeId, gender.Id);
        CreateUserRequest second = CreateRequest("bulk-second-customer@example.test", roleId, customerTypeId, gender.Id);
        IUserService users = scope.ServiceProvider.GetRequiredService<IUserService>();

        Assert.True((await users.CreateUser(single, ConfigureMembership)).IsSuccess);
        Result<string> rejected = await users.CreateUsers([first, second], (request, user, role, type) =>
            request.Email == second.Email ? Result<bool>.ValidationError("Membership rejected.") : ConfigureMembership(user, role, type));
        Assert.False(rejected.IsSuccess);
        await using NexoraDbContext reader = database.CreateContext();
        Assert.Equal(1, await reader.Users.CountAsync());
        Assert.Equal(1, await reader.OrganisationMemberships.CountAsync());
        Assert.Equal(1, await reader.UserRoles.CountAsync());

        Assert.True((await users.CreateUsers([first, second], (_, user, role, type) => ConfigureMembership(user, role, type))).IsSuccess);
        List<ApplicationUserRole> assignments = await reader.UserRoles.AsNoTracking().Include(x => x.User).Include(x => x.OrganisationMembership).ToListAsync();
        Assert.Equal(3, assignments.Count);
        Assert.Equal(new[] { single.Email, first.Email, second.Email }.Order(), assignments.Select(x => x.User.Email).Order());
        Assert.All(assignments, assignment =>
        {
            Assert.Equal(roleId, assignment.RoleId);
            Assert.Equal(customerTypeId, assignment.User.UserTypeId);
            OrganisationMembership membership = Assert.IsType<OrganisationMembership>(assignment.OrganisationMembership);
            Assert.Equal(organisation.Id, membership.OrganisationId);
            Assert.Equal(assignment.UserId, membership.UserId);
        });

        Result<bool> ConfigureMembership(ApplicationUser user, ApplicationRole role, UserType type)
        {
            if (type.Code != AppConstants.UserTypes.CustomerCode || role.RoleType.Code != AppConstants.RoleTypes.OrganisationCode)
            {
                return Result<bool>.ValidationError("Expected a Customer and an Organisation role.");
            }

            OrganisationMembership membership = new() { OrganisationId = organisation.Id };
            user.OrganisationMemberships.Add(membership);
            user.UserRoles.Add(new ApplicationUserRole { RoleId = role.Id, OrganisationMembership = membership });
            return Result<bool>.Success(true);
        }
    }

    [Fact]
    public async Task ResetsAndChangesPasswordsAndCleansUpOnlyExpiredUnconfirmedAccounts()
    {
        using SqliteTestDatabase database = new();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSharedServices(new ConfigurationBuilder().Build());
        services.AddScoped<NexoraDbContext>(_ => database.CreateContext());
        services.AddScoped<IUnitOfWork, Work>();
        services.AddIdentityCore<ApplicationUser>().AddRoles<ApplicationRole>().AddEntityFrameworkStores<NexoraDbContext>().AddDefaultTokenProviders();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IUserService accounts = scope.ServiceProvider.GetRequiredService<IUserService>();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        long type = await context.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.CustomerCode).Select(x => x.Id).SingleAsync();
        ApplicationUser account = new() { Email = "confirmed@example.test", UserName = "confirmed@example.test", UserTypeId = type, EmailConfirmed = true, CreatedAt = DateTime.UtcNow.AddDays(-30) };
        ApplicationUser expired = new() { Email = "expired@example.test", UserName = "expired@example.test", UserTypeId = type, CreatedAt = DateTime.UtcNow.AddDays(-30) };
        ApplicationUser recent = new() { Email = "recent@example.test", UserName = "recent@example.test", UserTypeId = type };
        foreach (ApplicationUser user in new[] { account, expired, recent })
        {
            Assert.True((await users.CreateAsync(user, "Initial!234")).Succeeded);
        }

        Assert.Throws<ArgumentException>(() => MessageEncoder.DecodeString("!!!"));
        ResetPasswordRequest reset = new()
        {
            Email = MessageEncoder.EncodeString(account.Email),
            ResetPasswordToken = MessageEncoder.EncodeString("invalid"),
            NewPassword = "AfterReset!234"
        };
        Assert.False((await accounts.ResetPassword(reset)).IsSuccess);
        reset.ResetPasswordToken = MessageEncoder.EncodeString(await users.GeneratePasswordResetTokenAsync(account));
        Assert.True((await accounts.ResetPassword(reset)).IsSuccess);
        Assert.False((await accounts.ChangePassword(account.Id, new ChangePasswordRequest { CurrentPassword = "wrong", NewPassword = "Changed!234" })).IsSuccess);
        Assert.True((await accounts.ChangePassword(account.Id, new ChangePasswordRequest { CurrentPassword = reset.NewPassword, NewPassword = "Changed!234" })).IsSuccess);

        DateTime past = DateTime.UtcNow.AddDays(-30);
        await context.Users.Where(x => x.Id == account.Id || x.Id == expired.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.CreatedAt, past));
        context.ChangeTracker.Clear();
        Assert.Equal(1, await accounts.DeleteUnconfirmedUsers(5));
        await using NexoraDbContext reader = database.CreateContext();
        Assert.Equal(new[] { account.Id, recent.Id }.Order(), (await reader.Users.Select(x => x.Id).ToListAsync()).Order());
    }

    private static CreateUserRequest CreateRequest(string email, string roleId, long typeId, long genderId) =>
        new() { FirstName = "Test", LastName = "Account", Email = email, Password = "Unused!", PhoneNumber = "123", RoleId = roleId, UserTypeId = (int)typeId, GenderId = (int)genderId };

    [Fact]
    public async Task GetUsersMatchesCombinedFiltersOnTheSameAssignmentAndReturnsHistoricalRolesOnce()
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser customer, Organisation first, Organisation second) = await SeedOrganisations(setup);
        ApplicationUser staff = await ClaimsControllerTests.AddUser(setup, "filtered-staff", SeedingConstants.UserTypes.StaffCode);
        ApplicationUser withoutMembership = await ClaimsControllerTests.AddUser(setup, "no-membership");
        customer.FirstName = "Search customer";
        customer.EmailConfirmed = true;
        Gender gender = new() { Code = "TEST", Name = "Test" };
        customer.Gender = gender;
        ApplicationUserRole historical = await setup.UserRoles.Include(x => x.OrganisationMembership)
            .SingleAsync(x => x.UserId == customer.Id && x.OrganisationMembership!.OrganisationId == second.Id);
        ApplicationRole member = await setup.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.MemberCode);
        historical.Role = member;
        historical.OrganisationMembership!.Active = false;
        await setup.SaveChangesAsync();
        DateTime day = new(2025, 6, 12);
        await setup.Users.Where(x => x.Id == customer.Id).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.CreatedAt, day.AddDays(1).AddTicks(-1)));
        ApplicationRole owner = await setup.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IUserService service = scope.ServiceProvider.GetRequiredService<IUserService>();

        GetUsersRequest request = new() { UserTypeId = customer.UserTypeId, GenderId = gender.Id, Active = true, EmailConfirmed = true, SearchTerm = "Search",
            RoleId = owner.Id, RoleTypeId = owner.RoleTypeId, OrganisationId = first.Id, StartDate = "2025-06-12", EndDate = "2025-06-12", PageSize = 1 };
        PagedResponse<UserResponse> page = Assert.IsType<PagedResponse<UserResponse>>((await service.GetUsers(request)).Value);
        UserResponse result = Assert.Single(page.Items!);
        Assert.Equal(customer.Id, result.UserId);
        Assert.Equal(1, Assert.IsType<MetaData>(page.MetaData).TotalCount);
        Assert.Contains(result.Roles, x => x.OrganisationId == second.Id && x.MembershipActive == false && x.RoleId == member.Id);
        Assert.Contains(result.Roles, x => x.OrganisationId == first.Id && x.MembershipActive == true && x.RoleId == owner.Id);
        request.RoleId = member.Id;
        Assert.Empty(Assert.IsType<PagedResponse<UserResponse>>((await service.GetUsers(request)).Value).Items!);

        UserResponse unassigned = Assert.IsType<UserResponse>((await service.GetUser(new GetUserRequest { UserId = withoutMembership.Id })).Value);
        Assert.Empty(unassigned.Roles);
        Assert.Equal(staff.Id, (await service.GetUser(new GetUserRequest { UserId = staff.Id })).Value?.UserId);
        Assert.Equal(ResultStatus.NotFound, (await service.GetUser(new GetUserRequest { UserId = Guid.NewGuid().ToString() })).Status);
        Assert.Equal(ResultStatus.ValidationError, (await service.GetUser(new GetUserRequest { UserId = "invalid" })).Status);
    }

    [Fact]
    public async Task GetUserStatisticsCountsAccountTypesConfirmationAndUtcPeriods()
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IUserService service = scope.ServiceProvider.GetRequiredService<IUserService>();
        Assert.Equal(0, (await service.GetUserStatistics()).Value?.TotalUsers);

        ApplicationUser first = await ClaimsControllerTests.AddUser(setup, "stats-staff-active", SeedingConstants.UserTypes.StaffCode);
        ApplicationUser second = await ClaimsControllerTests.AddUser(setup, "stats-staff-inactive", SeedingConstants.UserTypes.StaffCode);
        ApplicationUser third = await ClaimsControllerTests.AddUser(setup, "stats-customer-active");
        ApplicationUser fourth = await ClaimsControllerTests.AddUser(setup, "stats-customer-inactive");
        first.EmailConfirmed = true;
        third.EmailConfirmed = true;
        second.Active = false;
        fourth.Active = false;
        await setup.SaveChangesAsync();
        DateTime today = DateTime.UtcNow.Date;
        DateTime month = new(today.Year, today.Month, 1);
        DateTime year = new(today.Year, 1, 1);
        DateTime[] dates = [today, today.AddTicks(-1), month.AddTicks(-1), year.AddTicks(-1)];
        string[] ids = [first.Id, second.Id, third.Id, fourth.Id];
        for (int i = 0; i < ids.Length; i++)
        {
            string id = ids[i];
            DateTime date = dates[i];
            await setup.Users.Where(x => x.Id == id).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.CreatedAt, date));
        }

        UserStatisticsResponse statistics = Assert.IsType<UserStatisticsResponse>((await service.GetUserStatistics()).Value);
        Assert.Equal(4, statistics.TotalUsers);
        Assert.Equal(2, statistics.ActiveUsers);
        Assert.Equal(2, statistics.InactiveUsers);
        Assert.Equal(2, statistics.TotalStaff);
        Assert.Equal(2, statistics.TotalCustomers);
        Assert.Equal(1, statistics.ActiveStaff);
        Assert.Equal(1, statistics.InactiveStaff);
        Assert.Equal(1, statistics.ActiveCustomers);
        Assert.Equal(1, statistics.InactiveCustomers);
        Assert.Equal(2, statistics.ConfirmedUsers);
        Assert.Equal(2, statistics.UnconfirmedUsers);
        Assert.Equal(dates.Count(x => x >= today), statistics.UsersRegisteredToday);
        Assert.Equal(dates.Count(x => x >= month), statistics.UsersRegisteredThisMonth);
        Assert.Equal(dates.Count(x => x >= year), statistics.UsersRegisteredThisYear);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnlockUserAndUnlockUsersPreserveAccountStateAndSkipIneligibleLockouts(bool bulk)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        ApplicationUser locked = await ClaimsControllerTests.AddUser(setup, "locked-account");
        ApplicationUser expired = await ClaimsControllerTests.AddUser(setup, "expired-lockout");
        ApplicationUser disabled = await ClaimsControllerTests.AddUser(setup, "disabled-lockout");
        DateTimeOffset now = DateTimeOffset.UtcNow;
        locked.LockoutEnabled = true;
        locked.LockoutEnd = now.AddHours(1);
        locked.AccessFailedCount = 4;
        locked.PasswordHash = "controlled-hash";
        locked.Active = false;
        locked.EmailConfirmed = true;
        expired.LockoutEnabled = true;
        expired.LockoutEnd = now.AddHours(-1);
        disabled.LockoutEnabled = false;
        disabled.LockoutEnd = now.AddHours(1);
        await setup.SaveChangesAsync();
        string? previousStamp = locked.ConcurrencyStamp;
        int auditCount = await setup.AuditTrails.CountAsync();
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IUserService service = scope.ServiceProvider.GetRequiredService<IUserService>();

        string missing = Guid.NewGuid().ToString();
        if (bulk)
        {
            UnlockUsersResponse response = Assert.IsType<UnlockUsersResponse>((await service.UnlockUsers(new UnlockUsersRequest
                { UserIds = [locked.Id, locked.Id, expired.Id, disabled.Id, missing] })).Value);
            Assert.Equal(locked.Id, Assert.Single(response.Unlocked).UserId);
            Assert.Equal(new[] { locked.Id, expired.Id, disabled.Id, missing }, response.Skipped.Select(x => x.UserId));
            Assert.Equal(ResultStatus.ValidationError, (await service.UnlockUsers(new UnlockUsersRequest())).Status);
            Assert.Equal(ResultStatus.ValidationError, (await service.UnlockUsers(new UnlockUsersRequest { UserIds = ["invalid"] })).Status);
        }
        else
        {
            Assert.Equal(locked.Id, (await service.UnlockUser(new GetUserRequest { UserId = locked.Id })).Value);
            Assert.Equal(ResultStatus.ValidationError, (await service.UnlockUser(new GetUserRequest { UserId = expired.Id })).Status);
            Assert.Equal(ResultStatus.ValidationError, (await service.UnlockUser(new GetUserRequest { UserId = disabled.Id })).Status);
            Assert.Equal(ResultStatus.NotFound, (await service.UnlockUser(new GetUserRequest { UserId = missing })).Status);
            Assert.Equal(ResultStatus.ValidationError, (await service.UnlockUser(new GetUserRequest { UserId = "invalid" })).Status);
        }

        ApplicationUser stored = await setup.Users.AsNoTracking().SingleAsync(x => x.Id == locked.Id);
        Assert.False(stored.Active);
        Assert.True(stored.EmailConfirmed);
        Assert.True(stored.LockoutEnabled);
        Assert.Equal("controlled-hash", stored.PasswordHash);
        Assert.Null(stored.LockoutEnd);
        Assert.Equal(0, stored.AccessFailedCount);
        Assert.NotEqual(previousStamp, stored.ConcurrencyStamp);
        Assert.Equal(auditCount + 1, await setup.AuditTrails.CountAsync());
        Assert.False(await setup.AuditTrails.AnyAsync(x => x.NewValues != null && x.NewValues.Contains("controlled-hash")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ToggleUsersStatusLeavesAnEligibleOwnerAndPreservesOrderedSkips(bool firstOwnerStartsInactive)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser firstOwner, Organisation organisation, Organisation other) = await SeedOrganisations(setup);
        // Keep the second organisation independently owned so the shared organisation determines the batch outcome.
        ApplicationUser secondOwner = await ClaimsControllerTests.AddUser(setup, "other-eligible-owner");
        ApplicationRole role = await setup.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
        setup.UserRoles.AddRange(
            new ApplicationUserRole { User = secondOwner, Role = role, OrganisationMembership = new OrganisationMembership { User = secondOwner, Organisation = organisation } },
            new ApplicationUserRole { User = secondOwner, Role = role, OrganisationMembership = new OrganisationMembership { User = secondOwner, Organisation = other } });
        firstOwner.Active = !firstOwnerStartsInactive;
        ApplicationUser actor = await ClaimsControllerTests.AddUser(setup, "batch-operator", SeedingConstants.UserTypes.StaffCode);
        await setup.SaveChangesAsync();
        string? stamp = firstOwner.ConcurrencyStamp;
        string missing = Guid.NewGuid().ToString();
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        SetOrganisationContext(scope.ServiceProvider, actor.Id, null);
        IUserService service = scope.ServiceProvider.GetRequiredService<IUserService>();
        ToggleUsersStatusResponse result = Assert.IsType<ToggleUsersStatusResponse>((await service.ToggleUsersStatus(new ToggleUsersStatusRequest
            { UserIds = [firstOwner.Id, firstOwner.Id, secondOwner.Id, actor.Id, missing] })).Value);

        ToggledUserResponse toggled = Assert.Single(result.Toggled);
        Assert.Equal(firstOwner.Id, toggled.UserId);
        Assert.Equal(firstOwnerStartsInactive, toggled.Active);
        Assert.Equal(new[] { firstOwner.Id, secondOwner.Id, actor.Id, missing }, result.Skipped.Select(x => x.UserId));
        Assert.Contains(result.Skipped, x => x.UserId == secondOwner.Id && x.Reason.Contains("only eligible active Owner"));
        ApplicationUser stored = await setup.Users.AsNoTracking().SingleAsync(x => x.Id == firstOwner.Id);
        Assert.Equal(firstOwnerStartsInactive, stored.Active);
        Assert.NotEqual(stamp, stored.ConcurrencyStamp);
        Assert.True(await setup.OrganisationMemberships.AllAsync(x => x.Active));
        Assert.Equal(1, await setup.Users.CountAsync(x => x.Id == secondOwner.Id && x.Active));
    }

    [Theory]
    [InlineData("toggle")]
    [InlineData("unlock")]
    public async Task BulkAccountWritesRollbackWhenCommitFails(string operation)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        ApplicationUser first = await ClaimsControllerTests.AddUser(setup, "rollback-first");
        ApplicationUser second = await ClaimsControllerTests.AddUser(setup, "rollback-second");
        foreach (ApplicationUser user in new[] { first, second })
        {
            user.LockoutEnabled = true;
            user.LockoutEnd = DateTimeOffset.UtcNow.AddHours(1);
            user.AccessFailedCount = 4;
        }

        await setup.SaveChangesAsync();
        int auditsBefore = await setup.AuditTrails.CountAsync();
        await using WebApplication app = CreateApp(fixture, new RecordingQueue(), new RejectCommit());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IUserService service = scope.ServiceProvider.GetRequiredService<IUserService>();
        Func<Task> batch = operation == "toggle"
            ? () => service.ToggleUsersStatus(new ToggleUsersStatusRequest { UserIds = [first.Id, second.Id] })
            : () => service.UnlockUsers(new UnlockUsersRequest { UserIds = [first.Id, second.Id] });
        await Assert.ThrowsAsync<InvalidOperationException>(batch);
        await using NexoraDbContext reader = fixture.CreateContext();
        List<ApplicationUser> users = await reader.Users.OrderBy(x => x.UserName).ToListAsync();
        Assert.Equal(2, users.Count);
        Assert.All(users, x =>
        {
            Assert.True(x.Active);
            Assert.NotNull(x.LockoutEnd);
            Assert.Equal(4, x.AccessFailedCount);
        });
        Assert.Equal(auditsBefore, await reader.AuditTrails.CountAsync());
    }

    [Theory]
    [InlineData("self", ResultStatus.ValidationError)]
    [InlineData("super admin", ResultStatus.ValidationError)]
    [InlineData("last owner", ResultStatus.Conflict)]
    [InlineData("inactive owner account", ResultStatus.Conflict)]
    [InlineData("inactive owner membership", ResultStatus.Conflict)]
    [InlineData("inactive owner assignment", ResultStatus.Conflict)]
    [InlineData("inactive owner role", ResultStatus.Conflict)]
    [InlineData("inactive owner role type", ResultStatus.Conflict)]
    [InlineData("owner elsewhere", ResultStatus.Conflict)]
    [InlineData("eligible co-owner", ResultStatus.Success)]
    [InlineData("no owner role", ResultStatus.Success)]
    public async Task ToggleUserStatusProtectsSelfSuperAdminAndTheLastEligibleOwner(string scenario, ResultStatus expected)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        ApplicationUser actor = await ClaimsControllerTests.AddUser(setup, "toggle-operator", SeedingConstants.UserTypes.StaffCode);
        bool staffTarget = scenario is "self" or "super admin";
        ApplicationUser target = scenario == "self" ? actor : await ClaimsControllerTests.AddUser(setup, "toggle-target",
            staffTarget ? SeedingConstants.UserTypes.StaffCode : SeedingConstants.UserTypes.CustomerCode);
        Organisation organisation = new() { Name = "Protected organisation" };
        if (staffTarget)
        {
            setup.Staff.Add(new Staff { User = target });
            if (scenario == "super admin")
            {
                string superAdmin = await setup.Roles.Where(x => x.Code == SeedingConstants.Roles.SuperAdminCode).Select(x => x.Id).SingleAsync();
                setup.UserRoles.Add(new ApplicationUserRole { User = target, RoleId = superAdmin });
            }
        }
        else if (scenario != "no owner role")
        {
            ApplicationRole role = await setup.Roles.Include(x => x.RoleType).SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
            OrganisationMembership owner = new() { User = target, Organisation = organisation, IsCurrent = true };
            setup.UserRoles.Add(new ApplicationUserRole { User = target, Role = role, OrganisationMembership = owner });
            if (scenario != "last owner")
            {
                ApplicationUser other = await ClaimsControllerTests.AddUser(setup, "toggle-other-owner");
                other.Active = scenario != "inactive owner account";
                OrganisationMembership otherMembership = new() { User = other, Active = scenario != "inactive owner membership",
                    Organisation = scenario == "owner elsewhere" ? new Organisation { Name = "Other organisation" } : organisation };
                setup.UserRoles.Add(new ApplicationUserRole { User = other, Role = role, OrganisationMembership = otherMembership, Active = scenario != "inactive owner assignment" });
                role.Active = scenario != "inactive owner role";
                role.RoleType.Active = scenario != "inactive owner role type";
            }
        }
        await setup.SaveChangesAsync();

        int auditCount = await setup.AuditTrails.CountAsync();
        int membershipCount = await setup.OrganisationMemberships.CountAsync();
        int roleCount = await setup.UserRoles.CountAsync();
        string? stamp = target.ConcurrencyStamp;
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        SetOrganisationContext(scope.ServiceProvider, actor.Id, null);
        IUserService service = scope.ServiceProvider.GetRequiredService<IUserService>();

        Result<string> result = await service.ToggleUserStatus(new GetUserRequest { UserId = target.Id });
        Assert.Equal(expected, result.Status);
        ApplicationUser stored = await setup.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.Equal(expected != ResultStatus.Success, stored.Active);
        Assert.Equal(expected == ResultStatus.Success ? auditCount + 1 : auditCount, await setup.AuditTrails.CountAsync());
        if (expected != ResultStatus.Success)
        {
            Assert.Equal(stamp, stored.ConcurrencyStamp);
        }
        Assert.Equal(membershipCount, await setup.OrganisationMemberships.CountAsync());
        Assert.Equal(roleCount, await setup.UserRoles.CountAsync());
        if (staffTarget)
        {
            Assert.True(await setup.Staff.AnyAsync(x => x.UserId == target.Id && x.Active));
        }

        if (expected == ResultStatus.Success)
        {
            Assert.True((await service.ToggleUserStatus(new GetUserRequest { UserId = target.Id })).IsSuccess);
            Assert.True(await setup.Users.AnyAsync(x => x.Id == target.Id && x.Active));
        }
    }

    [SqlServerFact]
    public async Task SingleAndBulkAccountTogglesCannotDeactivateBothOwnersConcurrently()
    {
        SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable(SqlServerFact.ConnectionSetting))
        {
            InitialCatalog = $"NexoraUserToggleRace_{Guid.NewGuid():N}",
            MultipleActiveResultSets = false
        };
        DbContextOptions<NexoraDbContext> options = new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using NexoraDbContext setup = new(options);
        try
        {
            await setup.Database.MigrateAsync();
            await SeedApplicationData.EnsurePopulated(setup);
            ApplicationUser firstOwner = await ClaimsControllerTests.AddUser(setup, "first-race-owner");
            ApplicationUser secondOwner = await ClaimsControllerTests.AddUser(setup, "second-race-owner");
            ApplicationRole role = await setup.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
            Organisation organisation = new() { Name = "Concurrent ownership" };
            setup.UserRoles.AddRange(
                new ApplicationUserRole { User = firstOwner, Role = role, OrganisationMembership = new OrganisationMembership { Organisation = organisation, User = firstOwner } },
                new ApplicationUserRole { User = secondOwner, Role = role, OrganisationMembership = new OrganisationMembership { Organisation = organisation, User = secondOwner } });
            await setup.SaveChangesAsync();
            int auditsBefore = await setup.AuditTrails.CountAsync();

            ToggleReadGate gate = new("AspNetUsers", transactionalOnly: true);
            DbContextOptions<NexoraDbContext> gated = new DbContextOptionsBuilder<NexoraDbContext>(options).AddInterceptors(gate).Options;
            await using WebApplication app = CreateApp(new RecordingQueue(), builder => builder.Services.AddScoped(_ => new NexoraDbContext(gated)));
            await using AsyncServiceScope first = app.Services.CreateAsyncScope();
            await using AsyncServiceScope second = app.Services.CreateAsyncScope();
            Task<Result<string>> single = first.ServiceProvider.GetRequiredService<IUserService>().ToggleUserStatus(new GetUserRequest { UserId = firstOwner.Id });
            Task<Result<ToggleUsersStatusResponse>> bulk = second.ServiceProvider.GetRequiredService<IUserService>().ToggleUsersStatus(
                new ToggleUsersStatusRequest { UserIds = [secondOwner.Id] });
            try
            {
                await gate.BothRead.Task.WaitAsync(TimeSpan.FromSeconds(30));
            }
            finally
            {
                gate.Release.TrySetResult();
                await Task.WhenAll(single, bulk).WaitAsync(TimeSpan.FromSeconds(45));
            }

            Result<string> singleResult = await single;
            Result<ToggleUsersStatusResponse> bulkResult = await bulk;
            Assert.True(singleResult.IsSuccess || singleResult.Status == ResultStatus.Conflict);
            Assert.True(bulkResult.IsSuccess || bulkResult.Status == ResultStatus.Conflict);
            int toggled = (singleResult.IsSuccess ? 1 : 0) + (bulkResult.Value?.Toggled.Count ?? 0);
            Assert.Equal(1, toggled);
            await using NexoraDbContext reader = new(options);
            Assert.Equal(1, await reader.Users.CountAsync(x => (x.Id == firstOwner.Id || x.Id == secondOwner.Id) && x.Active));
            Assert.Equal(2, await reader.OrganisationMemberships.CountAsync(x => x.OrganisationId == organisation.Id && x.Active));
            Assert.Equal(auditsBefore + 1, await reader.AuditTrails.CountAsync());
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task ToggleUserStatusRotatesConcurrencyStampAfterChangingTheAccount()
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        ApplicationUser target = await ClaimsControllerTests.AddUser(setup, "single-toggle-stamp");
        string? before = target.ConcurrencyStamp;
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IUserService service = scope.ServiceProvider.GetRequiredService<IUserService>();

        Assert.True((await service.ToggleUserStatus(new GetUserRequest { UserId = target.Id })).IsSuccess);

        ApplicationUser persisted = await setup.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.False(persisted.Active);
        Assert.NotEqual(before, persisted.ConcurrencyStamp);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BulkAccountReadCountDoesNotGrowWithRequestedUsers(bool unlock)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        List<ApplicationUser> users = [];
        for (int i = 0; i < 4; i++)
        {
            ApplicationUser user = await ClaimsControllerTests.AddUser(setup, $"query-account-{i}", SeedingConstants.UserTypes.StaffCode);
            user.LockoutEnabled = true;
            user.LockoutEnd = DateTimeOffset.UtcNow.AddHours(1);
            users.Add(user);
        }
        await setup.SaveChangesAsync();

        BulkReadCounter counter = new();
        await using WebApplication app = CreateApp(fixture, new RecordingQueue(), counter);
        async Task<int> Execute(List<string> ids)
        {
            await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
            IUserService service = scope.ServiceProvider.GetRequiredService<IUserService>();
            counter.Count = 0;
            if (unlock)
            {
                UnlockUsersResponse response = Assert.IsType<UnlockUsersResponse>((await service.UnlockUsers(new UnlockUsersRequest { UserIds = ids })).Value);
                Assert.Equal(ids.Count, response.Unlocked.Count);
            }
            else
            {
                ToggleUsersStatusResponse response = Assert.IsType<ToggleUsersStatusResponse>((await service.ToggleUsersStatus(new ToggleUsersStatusRequest { UserIds = ids })).Value);
                Assert.Equal(ids.Count, response.Toggled.Count);
            }

            return counter.Count;
        }

        int one = await Execute([users[0].Id]);
        int three = await Execute(users.Skip(1).Select(x => x.Id).ToList());
        Assert.True(one > 0);
        Assert.Equal(one, three);
    }

    private sealed class BulkReadCounter : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        public int Count { get; set; }

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
            {
                Count++;
            }

            return ValueTask.FromResult(result);
        }
    }

    [Theory]
    [InlineData("super admin", false)]
    [InlineData("staff", true)]
    [InlineData("customer", true)]
    public async Task UnlockUserPreservesAccountRoleClaimAndMembershipState(string scenario, bool inactive)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        bool customer = scenario == "customer";
        ApplicationUser user = await ClaimsControllerTests.AddUser(setup, "unlock-target",
            customer ? SeedingConstants.UserTypes.CustomerCode : SeedingConstants.UserTypes.StaffCode);
        string code = scenario == "super admin" ? SeedingConstants.Roles.SuperAdminCode
            : customer ? SeedingConstants.Roles.MemberCode : SeedingConstants.Roles.SupportCode;
        ApplicationRole role = await setup.Roles.SingleAsync(x => x.Code == code);
        OrganisationMembership? membership = customer
            ? new OrganisationMembership { Organisation = new Organisation { Name = "Unlock membership" }, User = user, IsCurrent = true }
            : null;
        ApplicationUserRole roleAssignment = new() { User = user, Role = role, OrganisationMembership = membership };
        ApplicationUserClaim claim = new() { User = user, OrganisationMembership = membership, ClaimType = "permission", ClaimValue = "get-organisation", Active = true };
        setup.AddRange(roleAssignment, claim);
        user.LockoutEnabled = true;
        user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(20);
        user.AccessFailedCount = 5;
        user.EmailConfirmed = true;
        user.Active = !inactive;
        user.PasswordHash = "controlled-unlock-password-hash";
        await setup.SaveChangesAsync();

        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IUserService service = scope.ServiceProvider.GetRequiredService<IUserService>();
        Assert.Equal(user.Id, (await service.UnlockUser(new GetUserRequest { UserId = user.Id })).Value);
        Assert.Equal(ResultStatus.ValidationError, (await service.UnlockUser(new GetUserRequest { UserId = user.Id })).Status);

        await using NexoraDbContext reader = fixture.CreateContext();
        ApplicationUser stored = await reader.Users.SingleAsync(x => x.Id == user.Id);
        Assert.Null(stored.LockoutEnd);
        Assert.Equal(0, stored.AccessFailedCount);
        Assert.True(stored.LockoutEnabled);
        Assert.True(stored.EmailConfirmed);
        Assert.Equal(!inactive, stored.Active);
        Assert.Equal(user.PasswordHash, stored.PasswordHash);
        Assert.True(await reader.UserRoles.AnyAsync(x => x.Id == roleAssignment.Id && x.RoleId == role.Id
            && x.OrganisationMembershipId == roleAssignment.OrganisationMembershipId && x.Active));
        Assert.True(await reader.UserClaims.AnyAsync(x => x.Id == claim.Id && x.OrganisationMembershipId == claim.OrganisationMembershipId
            && x.ClaimValue == claim.ClaimValue && x.Active));
        if (membership is not null)
        {
            Assert.True(await reader.OrganisationMemberships.AnyAsync(x => x.Id == membership.Id && x.Active && x.IsCurrent));
        }
    }

    [SqlServerTheory]
    [InlineData("single toggle")]
    [InlineData("bulk toggle")]
    [InlineData("bulk unlock")]
    [InlineData("bulk create")]
    public async Task RetryAfterFailedCommitDiscardsTrackedStateAndCommitsAccountChangesOnce(string operation)
    {
        SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable(SqlServerFact.ConnectionSetting))
        {
            InitialCatalog = $"NexoraAccountRetry_{Guid.NewGuid():N}",
            MultipleActiveResultSets = false
        };
        DbContextOptions<NexoraDbContext> options = new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using NexoraDbContext setup = new(options);
        try
        {
            await setup.Database.MigrateAsync();
            await SeedApplicationData.EnsurePopulated(setup);
            (ApplicationUser first, Organisation organisation, Organisation other) = await SeedOrganisations(setup);
            ApplicationUser second = await ClaimsControllerTests.AddUser(setup, "retry-second-owner");
            ApplicationRole owner = await setup.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
            setup.UserRoles.AddRange(
                new ApplicationUserRole { User = second, Role = owner, OrganisationMembership = new OrganisationMembership { User = second, Organisation = organisation } },
                new ApplicationUserRole { User = second, Role = owner, OrganisationMembership = new OrganisationMembership { User = second, Organisation = other } });
            first.LockoutEnabled = true;
            first.LockoutEnd = DateTimeOffset.UtcNow.AddHours(1);
            first.AccessFailedCount = 5;
            await setup.SaveChangesAsync();
            int audits = await setup.AuditTrails.CountAsync();
            int users = await setup.Users.CountAsync();

            RetryFirstCommit failure = new();
            DbContextOptions<NexoraDbContext> retrying = new DbContextOptionsBuilder<NexoraDbContext>()
                .UseSqlServer(connection.ConnectionString, sql => sql.EnableRetryOnFailure(1, TimeSpan.FromSeconds(1), null))
                .AddInterceptors(failure).Options;
            RecordingQueue queue = new();
            await using WebApplication app = CreateApp(queue, builder => builder.Services.AddScoped(_ => new NexoraDbContext(retrying)));
            await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
            IUserService service = scope.ServiceProvider.GetRequiredService<IUserService>();
            string missing = Guid.NewGuid().ToString();
            if (operation == "single toggle")
            {
                Assert.Equal(first.Id, (await service.ToggleUserStatus(new GetUserRequest { UserId = first.Id })).Value);
            }
            else if (operation == "bulk toggle")
            {
                ToggleUsersStatusResponse result = Assert.IsType<ToggleUsersStatusResponse>((await service.ToggleUsersStatus(
                    new ToggleUsersStatusRequest { UserIds = [first.Id, first.Id, second.Id, missing] })).Value);
                Assert.Equal(first.Id, Assert.Single(result.Toggled).UserId);
                Assert.Equal(new[] { first.Id, second.Id, missing }, result.Skipped.Select(x => x.UserId));
                Assert.Contains(result.Skipped, x => x.UserId == second.Id && x.Reason.Contains("only eligible active Owner"));
            }
            else if (operation == "bulk unlock")
            {
                UnlockUsersResponse result = Assert.IsType<UnlockUsersResponse>((await service.UnlockUsers(
                    new UnlockUsersRequest { UserIds = [first.Id, first.Id, second.Id, missing] })).Value);
                Assert.Equal(first.Id, Assert.Single(result.Unlocked).UserId);
                Assert.Equal(new[] { first.Id, second.Id, missing }, result.Skipped.Select(x => x.UserId));
            }
            else
            {
                IStaffService staff = scope.ServiceProvider.GetRequiredService<IStaffService>();
                string roleId = await setup.Roles.Where(x => x.Code == SeedingConstants.Roles.SupportCode).Select(x => x.Id).SingleAsync();
                long staffType = await setup.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.StaffCode).Select(x => x.Id).SingleAsync();
                long genderId = await setup.Genders.OrderBy(x => x.Id).Select(x => x.Id).FirstAsync();
                List<CreateStaffRequest> requests = [];
                foreach (string email in new[] { "retry-staff-one@example.test", "retry-staff-two@example.test" })
                {
                    requests.Add(new CreateStaffRequest { FirstName = "Retry", LastName = "Staff", Email = email, PhoneNumber = "123456789",
                        Password = "Unused-Request-8!", RoleId = roleId, UserTypeId = checked((int)staffType), GenderId = checked((int)genderId) });
                }
                Assert.Equal(ResultStatus.Created, (await staff.CreateStaffs(requests)).Status);
            }

            Assert.Equal(2, failure.Commits);
            await using NexoraDbContext reader = new(options);
            ApplicationUser stored = await reader.Users.SingleAsync(x => x.Id == first.Id);
            Assert.Equal(!operation.EndsWith("toggle", StringComparison.Ordinal), stored.Active);
            Assert.True(await reader.Users.AnyAsync(x => x.Id == second.Id && x.Active));
            if (operation == "bulk unlock")
            {
                Assert.Null(stored.LockoutEnd);
                Assert.Equal(0, stored.AccessFailedCount);
            }

            bool created = operation == "bulk create";
            Assert.Equal(users + (created ? 2 : 0), await reader.Users.CountAsync());
            Assert.Equal(created ? 2 : 0, await reader.Staff.CountAsync());
            Assert.Equal(created ? 2 : 0, queue.Enqueued);
            Assert.Equal(audits + (created ? 4 : 1), await reader.AuditTrails.CountAsync());
            if (created)
            {
                string[] createdUserIds = await reader.Staff.Select(x => x.UserId).ToArrayAsync();
                foreach (string userId in createdUserIds)
                {
                    string assignmentId = await reader.UserRoles.Where(x => x.UserId == userId).Select(x => x.Id).SingleAsync();
                    Assert.Equal(1, await reader.AuditTrails.CountAsync(x => x.EntityType == nameof(ApplicationUser) && x.EntityId == userId));
                    Assert.Equal(1, await reader.AuditTrails.CountAsync(x => x.EntityType == nameof(ApplicationUserRole) && x.EntityId == assignmentId));
                }
            }
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync();
        }
    }

    private sealed class RetryFirstCommit : Microsoft.EntityFrameworkCore.Diagnostics.DbTransactionInterceptor
    {
        public int Commits { get; private set; }

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult> TransactionCommittingAsync(
            System.Data.Common.DbTransaction transaction, Microsoft.EntityFrameworkCore.Diagnostics.TransactionEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult result, CancellationToken cancellationToken = default)
        {
            Commits++;
            return Commits == 1
                ? ValueTask.FromException<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult>(new TimeoutException("Controlled retry before commit."))
                : ValueTask.FromResult(result);
        }
    }
}
