using Microsoft.AspNetCore.Identity;
using Nexora.Models.Entities.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nexora.Data.Context;
using Nexora.Data.Extensions;
using Nexora.Data.Infrastructure.Auditing;
using Nexora.Data.Infrastructure.Tracking;
using Nexora.Data.Interfaces;
using Nexora.Models.Configurations;

namespace Nexora.Data.DependencyInjection;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddNexoraData(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.TryAddScoped<ICurrentUser, HttpCurrentUser>();
        services.TryAddScoped<IAuditMetadataProvider, AuditMetadataProvider>();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<IUnitOfWork, UnitOfWork.UnitOfWork>();
        services.AddDbContext<NexoraDbContext>((provider, options) =>
        {
            IConfiguration configuration = provider.GetRequiredService<IConfiguration>();
            DatabaseConfig? database = configuration.GetSection("Database").Get<DatabaseConfig>();
            options.UseSqlServer(database.BuildConnectionString(configuration.GetConnectionString("Nexora")));
        });

        services.AddAuthentication();
        services.AddDataProtection();
        services.AddIdentityCore<ApplicationUser>(options => options.User.RequireUniqueEmail = true)
            .AddRoles<ApplicationRole>().AddSignInManager().AddEntityFrameworkStores<NexoraDbContext>().AddDefaultTokenProviders();

        return services;
    }
}