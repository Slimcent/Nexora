using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nexora.Data.Context;
using Nexora.Data.Infrastructure.Tracking;
using Nexora.Data.Interfaces;

namespace Nexora.Data.DependencyInjection;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddNexoraData(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.TryAddScoped<ICurrentUser, HttpCurrentUser>();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<IUnitOfWork, UnitOfWork.UnitOfWork>();
        services.AddDbContext<NexoraDbContext>((provider, options) =>
        {
            IConfiguration configuration = provider.GetRequiredService<IConfiguration>();
            string? connectionString = configuration.GetConnectionString("Nexora");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException("ConnectionStrings:Nexora is required to resolve NexoraDbContext.");
            }

            options.UseSqlServer(connectionString);
        });

        return services;
    }
}
