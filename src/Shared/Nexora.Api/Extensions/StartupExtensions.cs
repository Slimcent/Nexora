using Hangfire;
using Microsoft.EntityFrameworkCore;
using Nexora.Data.Context;
using Nexora.Data.SeedData;

namespace Nexora.Api.Extensions;

internal enum StartupCommand
{
    Serve,
    SeedReferenceData,
    ProvisionInitialAdmin
}

internal static class StartupExtensions
{
    private const string SeedArgument = "--seed-reference-data";
    private const string ProvisionArgument = "--provision-initial-admin";

    internal static (StartupCommand Command, string[] Arguments) ParseStartupCommand(string[] args)
    {
        bool seed = args.Contains(SeedArgument, StringComparer.Ordinal);
        bool provision = args.Contains(ProvisionArgument, StringComparer.Ordinal);
        if (seed && provision)
        {
            throw new InvalidOperationException("Run the reference-data and administrator commands separately.");
        }

        StartupCommand command = seed ? StartupCommand.SeedReferenceData
            : provision ? StartupCommand.ProvisionInitialAdmin : StartupCommand.Serve;
        return (command, args.Where(argument => argument != SeedArgument && argument != ProvisionArgument).ToArray());
    }

    internal static async Task<int> ExecuteStartupAsync(this WebApplication app, StartupCommand command)
    {
        if (command == StartupCommand.SeedReferenceData)
        {
            await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
            NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
            if ((await context.Database.GetPendingMigrationsAsync()).Any())
            {
                throw new InvalidOperationException("Apply the pending database migrations before running reference-data initialisation.");
            }

            await SeedApplicationData.EnsurePopulated(context);
            return 0;
        }

        if (!await app.InitialiseAsync(provisionAdmin: command == StartupCommand.ProvisionInitialAdmin))
        {
            return 1;
        }

        if (command == StartupCommand.Serve)
        {
            app.ConfigurePipeline();
            if (app.Environment.IsDevelopment())
            {
                app.UseHangfireDashboard("/hangfire");
            }

            app.MapControllers();
            await app.RunAsync();
        }

        return 0;
    }

    internal static async Task<bool> InitialiseAsync(this WebApplication app, bool provisionAdmin)
    {
        try
        {
            if (provisionAdmin)
            {
                if (!app.Environment.IsProduction())
                {
                    throw new InvalidOperationException("The initial administrator command requires the Production environment.");
                }

                await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
                await app.ProvisionAccountsAsync(scope.ServiceProvider, administratorOnly: true);
            }
            else
            {
                await app.InitializeDevelopmentDatabaseAsync();
            }

            return true;
        }
        catch (AccountProvisioningValidationException failure)
        {
            ILogger<Program> logger = app.Services.GetRequiredService<ILogger<Program>>();
            foreach ((string field, string code, string description) in failure.Errors)
            {
                logger.LogError("Initial account provisioning rejected {ConfigurationField} ({ErrorCode}). {Description}",
                    field, code, description);
            }

            return false;
        }
    }
}