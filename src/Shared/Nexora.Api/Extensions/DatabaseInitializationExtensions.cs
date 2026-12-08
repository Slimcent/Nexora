using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Nexora.Data.Context;
using Nexora.Data.SeedData;
using Nexora.Models.Configurations;
using Nexora.Models.Entities.Identity;

namespace Nexora.Api.Extensions;

internal static class DatabaseInitializationExtensions
{
    internal static async Task InitializeDevelopmentDatabaseAsync(this WebApplication app, CancellationToken cancellationToken = default)
    {
        if (!app.Environment.IsDevelopment() || !app.Configuration.GetValue("DatabaseInitialization:Automatic", true)
            || (string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Nexora"))
                && string.IsNullOrWhiteSpace(app.Configuration["Database:Host"])))
        {
            return;
        }

        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        if (!context.Database.GetDbConnection().DataSource.StartsWith("(localdb)\\", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        await ProvisionAccountsAsync(app, scope.ServiceProvider, administratorOnly: false, cancellationToken, initializeDatabase: true);
    }

    internal static async Task ProvisionAccountsAsync(this WebApplication app, IServiceProvider services, bool administratorOnly,
        CancellationToken cancellationToken = default, bool initializeDatabase = false)
    {
        Seed settings = app.Configuration.GetSection("Seed").Get<Seed>() ?? new Seed();
        NexoraDbContext context = services.GetRequiredService<NexoraDbContext>();
        UserManager<ApplicationUser> users = services.GetRequiredService<UserManager<ApplicationUser>>();
        ILogger<Program> logger = services.GetRequiredService<ILogger<Program>>();
        (SeedAccount? Admin, SeedAccount? Customer) accounts = default;
        bool skipAccounts = false;
        try
        {
            accounts = await AccountProvisioning.ValidateAsync(users, settings, administratorOnly, cancellationToken);
        }
        catch (AccountProvisioningValidationException failure) when (initializeDatabase)
        {
            LogOptionalProvisioningFailure(logger, failure);
            skipAccounts = true;
        }

        if (initializeDatabase)
        {
            await context.Database.MigrateAsync(cancellationToken);
            logger.LogInformation("Development database migrations are current.");
            await SeedApplicationData.EnsurePopulated(context, cancellationToken: cancellationToken);
            logger.LogInformation("Development reference-data seeding is complete.");
        }

        if (skipAccounts)
        {
            return;
        }

        if (accounts.Admin is null && accounts.Customer is null)
        {
            logger.LogInformation("No initial development accounts are configured.");
            return;
        }

        try
        {
            await AccountProvisioning.ProvisionAsync(context, users, accounts, cancellationToken);
            logger.LogInformation("Initial-account provisioning completed. Admin configured: {AdminConfigured}; Customer configured: {CustomerConfigured}.",
                accounts.Admin is not null, accounts.Customer is not null);
        }
        catch (AccountProvisioningValidationException failure) when (initializeDatabase)
        {
            LogOptionalProvisioningFailure(logger, failure);
        }
    }

    private static void LogOptionalProvisioningFailure(ILogger<Program> logger, AccountProvisioningValidationException failure)
    {
        foreach ((string field, string code, string description) in failure.Errors)
        {
            logger.LogWarning("Optional development account provisioning skipped for {ConfigurationField} ({ErrorCode}). {Description}",
                field, code, description);
        }
    }
}