using Nexora.Api.Extensions;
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

        await using WebApplication app = builder.Build();
        return await app.ExecuteStartupAsync(command);
    }
}