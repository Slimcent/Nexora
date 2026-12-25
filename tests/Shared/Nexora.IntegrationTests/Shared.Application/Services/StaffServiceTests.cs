using Microsoft.AspNetCore.Builder;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Data.Context;
using Nexora.Data.SeedData;
using Nexora.IntegrationTests.Api.Controllers;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Pagination;
using Nexora.Models.Results;
using Shared.Application.Interfaces;
using Xunit;
using SqlServerFact = Nexora.IntegrationTests.Data.SeedData.SqlServerSeedApplicationDataTests.SqlServerFactAttribute;
using static Nexora.IntegrationTests.Api.Controllers.OrganisationControllerTests;

namespace Nexora.IntegrationTests.Shared.Application.Services;

public sealed class StaffServiceTests
{
    [SqlServerFact]
    public async Task StaffQueriesTranslateOnSqlServerAndRespectProfileAccountAndRoleFilters()
    {
        SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable(SqlServerFact.ConnectionSetting))
        {
            InitialCatalog = $"NexoraStaffQueries_{Guid.NewGuid():N}",
            MultipleActiveResultSets = false
        };
        DbContextOptions<NexoraDbContext> options = new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using NexoraDbContext setup = new(options);
        try
        {
            await setup.Database.MigrateAsync();
            await SeedApplicationData.EnsurePopulated(setup);
            DateTime today = DateTime.UtcNow.Date;
            DateTime day = today.AddDays(1).AddTicks(-1);
            (_, Staff first, Gender gender) = await SeedStaff(setup, withAddress: true);
            ApplicationUser secondUser = await ClaimsControllerTests.AddUser(setup, "statistic-super-admin", SeedingConstants.UserTypes.StaffCode);
            secondUser.FirstName = first.User.FirstName;
            secondUser.LastName = first.User.LastName;
            secondUser.Gender = gender;
            secondUser.Active = false;
            Staff second = new() { User = secondUser, Active = true };
            first.Active = false;
            string superAdmin = await setup.Roles.Where(x => x.Code == SeedingConstants.Roles.SuperAdminCode).Select(x => x.Id).SingleAsync();
            secondUser.UserRoles.Add(new ApplicationUserRole { RoleId = superAdmin });
            setup.Staff.Add(second);
            await setup.SaveChangesAsync();
            await setup.Staff.Where(x => x.Id == first.Id).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.CreatedAt, day));
            await setup.Staff.Where(x => x.Id == second.Id).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.CreatedAt, today));
            await using WebApplication app = CreateApp(new RecordingQueue(), builder => builder.Services.AddScoped(_ => new NexoraDbContext(options)));
            await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
            IStaffService service = scope.ServiceProvider.GetRequiredService<IStaffService>();

            StaffStatisticsResponse totals = Assert.IsType<StaffStatisticsResponse>((await service.GetStaffStatistics()).Value);
            Assert.Equal(2, totals.TotalStaff);
            Assert.Equal(1, totals.ActiveStaff);
            Assert.Equal(1, totals.InactiveStaff);
            Assert.Equal(1, totals.ActiveStaffAccounts);
            Assert.Equal(1, totals.InactiveStaffAccounts);
            Assert.Equal(1, totals.TotalSupportStaff);
            Assert.Equal(1, totals.TotalSuperAdmins);
            Assert.Equal(2, totals.StaffRegisteredToday);
            Assert.Equal(2, totals.StaffRegisteredThisMonth);
            Assert.Equal(2, totals.StaffRegisteredThisYear);

            string date = today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            string support = await setup.Roles.Where(x => x.Code == SeedingConstants.Roles.SupportCode).Select(x => x.Id).SingleAsync();
            GetStaffsRequest request = new() { SearchTerm = first.User.LastName, RoleId = support, GenderId = first.User.GenderId,
                StaffActive = false, UserActive = true, StartDate = date, EndDate = date, PageSize = 1 };
            PagedResponse<StaffDetailsResponse> page = Assert.IsType<PagedResponse<StaffDetailsResponse>>((await service.GetStaffs(request)).Value);
            StaffDetailsResponse profile = Assert.Single(page.Items!);
            Assert.Equal(first.Id, profile.StaffId);
            Assert.Equal(first.UserId, profile.UserId);
            Assert.Equal("SUPPORT", Assert.Single(profile.PlatformRoles).Code);
            Assert.False(profile.StaffActive);
            Assert.True(profile.UserActive);
            Assert.Equal(1, Assert.IsType<MetaData>(page.MetaData).TotalCount);
            request.UserActive = false;
            Assert.Empty(Assert.IsType<PagedResponse<StaffDetailsResponse>>((await service.GetStaffs(request)).Value).Items!);

            string[] orderedIds = await setup.Staff.OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync();
            for (int pageNumber = 1; pageNumber <= 2; pageNumber++)
            {
                PagedResponse<StaffDetailsResponse> ordered = Assert.IsType<PagedResponse<StaffDetailsResponse>>((await service.GetStaffs(
                    new GetStaffsRequest { PageSize = 1, PageNumber = pageNumber })).Value);
                Assert.Equal(orderedIds[pageNumber - 1], Assert.Single(ordered.Items!).StaffId);
                MetaData metadata = Assert.IsType<MetaData>(ordered.MetaData);
                Assert.Equal(pageNumber, metadata.CurrentPage);
                Assert.Equal(2, metadata.TotalCount);
            }
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task CreateStaffsRejectsNullAndEmptyInputAndStaffQueriesReturnZeroFromEmptyDatabase()
    {
        using SqliteTestDatabase fixture = new();
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IStaffService service = scope.ServiceProvider.GetRequiredService<IStaffService>();
        Assert.False((await service.CreateStaffs(null!)).IsSuccess);
        Assert.False((await service.CreateStaffs([])).IsSuccess);
        Assert.Equal(0, (await service.GetStaffStatistics()).Value?.TotalStaff);
        Assert.Empty(Assert.IsType<PagedResponse<StaffDetailsResponse>>((await service.GetStaffs(new GetStaffsRequest())).Value).Items!);
    }

    [SqlServerFact]
    public async Task CreateStaffsCommitFailureRollsBackEveryAccountRoleProfileAndAudit()
    {
        SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable(SqlServerFact.ConnectionSetting))
        {
            InitialCatalog = $"NexoraBulkStaffRollback_{Guid.NewGuid():N}",
            MultipleActiveResultSets = false
        };
        DbContextOptions<NexoraDbContext> options = new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using NexoraDbContext setup = new(options);
        try
        {
            await setup.Database.MigrateAsync();
            await SeedApplicationData.EnsurePopulated(setup);
            string role = await setup.Roles.Where(x => x.Code == SeedingConstants.Roles.SupportCode).Select(x => x.Id).SingleAsync();
            int type = checked((int)await setup.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.StaffCode).Select(x => x.Id).SingleAsync());
            int gender = checked((int)await setup.Genders.OrderBy(x => x.Id).Select(x => x.Id).FirstAsync());
            int audits = await setup.AuditTrails.CountAsync();
            List<CreateStaffRequest> requests = [];
            foreach (string email in new[] { "rollback-one@example.test", "rollback-two@example.test" })
            {
                requests.Add(new CreateStaffRequest { FirstName = "Bulk", LastName = "Rollback", Email = email,
                    PhoneNumber = "123456789", Password = "Unused-Request-8!", RoleId = role, UserTypeId = type, GenderId = gender });
            }

            DbContextOptions<NexoraDbContext> failing = new DbContextOptionsBuilder<NexoraDbContext>(options).AddInterceptors(new RejectCommit()).Options;
            RecordingQueue queue = new();
            await using WebApplication app = CreateApp(queue, builder => builder.Services.AddScoped(_ => new NexoraDbContext(failing)));
            await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
            IStaffService service = scope.ServiceProvider.GetRequiredService<IStaffService>();
            InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateStaffs(requests));
            Assert.Equal("Controlled information update commit failure.", error.Message);

            await using NexoraDbContext reader = new(options);
            Assert.False(await reader.Users.AnyAsync());
            Assert.False(await reader.Staff.AnyAsync());
            Assert.False(await reader.UserRoles.AnyAsync());
            Assert.Equal(audits, await reader.AuditTrails.CountAsync());
            Assert.Equal(0, queue.Enqueued);
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync();
        }
    }
}