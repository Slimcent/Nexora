using Nexora.Api.Extensions;
using Nexora.BackgroundTasks.Configuration;
using Nexora.Data.Extensions;
using Nexora.Models.Configurations;
using Nexora.Data.DependencyInjection;

namespace Nexora.Api;

public class Program
{
    public static async Task<int> Main(string[] args)
    {
        (StartupCommand command, string[] arguments) = StartupExtensions.ParseStartupCommand(args);
        WebApplicationBuilder builder = WebApplication.CreateBuilder(arguments);
        builder.AddLocalEnvironment();
        builder.ConfigureLogging();

        builder.Services.AddNexoraApi(builder.Configuration);
        builder.Services.AddNexoraData();

        if (command == StartupCommand.Serve)
        {
            DatabaseConfig? database = builder.Configuration.GetSection("Database").Get<DatabaseConfig>();
            builder.Configuration["ConnectionStrings:Nexora"] = database.BuildConnectionString(builder.Configuration.GetConnectionString("Nexora"));
            builder.Services.AddBackgroundTasks(builder.Configuration);
        }

        await using WebApplication app = builder.Build();
        return await app.ExecuteStartupAsync(command);
    }
}