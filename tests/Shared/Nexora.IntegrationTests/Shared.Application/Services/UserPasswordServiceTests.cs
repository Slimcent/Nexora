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

public class UserPasswordServiceTests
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

    [Fact]
    public void RandomPasswordMeetsIdentityCharacterRequirements()
    {
        string password = AuthExtension.GenerateRandomPassword(new PasswordOptions { RequiredLength = 14, RequiredUniqueChars = 12 });
        Assert.True(password.Length >= 14);
        Assert.True(password.Distinct().Count() >= 12);
        Assert.Contains(password, char.IsUpper);
        Assert.Contains(password, char.IsLower);
        Assert.Contains(password, char.IsDigit);
        Assert.Contains(password, x => !char.IsLetterOrDigit(x));
    }

    private static CreateUserRequest CreateRequest(string email, string roleId, long typeId, long genderId) =>
        new() { FirstName = "Test", LastName = "Account", Email = email, Password = "Unused!", PhoneNumber = "123", RoleId = roleId, UserTypeId = (int)typeId, GenderId = (int)genderId };
}
