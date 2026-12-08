using Microsoft.EntityFrameworkCore;
using Nexora.Data.Context;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Exceptions;
using Xunit;
using DataUnitOfWork = Nexora.Data.UnitOfWork.UnitOfWork;

namespace Nexora.IntegrationTests.Data.Infrastructure.Tracking;

public class LookupProtectionTests
{
    [Theory]
    [InlineData("delete", false)]
    [InlineData("code", true)]
    [InlineData("flag", true)]
    public async Task DetachedChangesCannotBypassProtection(string action, bool asynchronous)
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        Gender original = new() { Code = "PROTECTED", Name = "Protected", IsSystemDefined = true };
        context.Genders.Add(original);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        Gender detached = new() { Id = original.Id, Code = "RENAMED", Name = original.Name };
        if (action == "delete")
        {
            context.Remove(detached);
        }
        else
        {
            context.Attach(detached);
            context.Entry(detached).Property(action == "code" ? nameof(Gender.Code) : nameof(Gender.IsSystemDefined)).IsModified = true;
        }

        ConflictException error = asynchronous
            ? await Assert.ThrowsAsync<ConflictException>(() => context.SaveChangesAsync())
            : Assert.Throws<ConflictException>(() => context.SaveChanges());
        Assert.Contains("PROTECTED", error.Message);
        Gender stored = await context.Genders.AsNoTracking().SingleAsync();
        Assert.Equal("PROTECTED", stored.Code);
        Assert.True(stored.IsSystemDefined);
    }

    [Fact]
    public async Task CustomLookupSupportsRenameAndDelete()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        Gender custom = new() { Code = "CUSTOM", Name = "Custom" };
        context.Genders.Add(custom);
        context.SaveChanges();
        custom.Code = "CUSTOM_RENAMED";
        await context.SaveChangesAsync();
        Assert.Equal("CUSTOM_RENAMED", await context.Genders.Select(gender => gender.Code).SingleAsync());

        context.Remove(custom);
        context.SaveChanges();
        Assert.Empty(await context.Genders.ToListAsync());
    }

    [Fact]
    public async Task RepositoryAndUnitOfWorkAuditAllowedUpdatesAndRollBackAfterRejection()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await using DataUnitOfWork unit = new(context);
        await unit.BeginTransactionAsync();
        ApplicationRole role = await context.Roles.AsNoTracking().SingleAsync(value => value.Code == SeedingConstants.Roles.MemberCode);
        string? originalDescription = role.Description;

        // A detached patch does not carry the stored protection flag.
        ApplicationRole patch = new() { Id = role.Id, ConcurrencyStamp = role.ConcurrencyStamp, Description = "Allowed description" };
        context.Attach(patch);
        context.Entry(patch).Property(value => value.Description).IsModified = true;
        await unit.SaveChangesAsync();
        Assert.True(patch.IsSystemDefined);
        Assert.Equal("Allowed description", await context.Roles.Where(value => value.Id == role.Id)
            .Select(value => value.Description).SingleAsync());
        Assert.True(await context.AuditTrails.AnyAsync(audit => audit.EntityId == role.Id));

        Assert.True(unit.GetRepository<ApplicationRole>().Delete(patch));
        await Assert.ThrowsAsync<ConflictException>(() => unit.SaveChangesAsync());
        await unit.RollbackTransactionAsync();
        Assert.Equal(originalDescription, await context.Roles.Where(value => value.Id == role.Id)
            .Select(value => value.Description).SingleAsync());
        Assert.Empty(await context.AuditTrails.ToListAsync());
    }
}