using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Models.Extensions;

namespace Nexora.Models.Configurations.ConfigurationsBinder
{
    public static class ConfigurationBinder
    {
        public static IServiceCollection BindConfigurations(this IServiceCollection services, IConfiguration configuration)
        {
            JwtSettings jwt = new();
            
            configuration.GetSection("JwtSettings").Bind(jwt);
            services.AddSingleton(jwt.Validate());

            return services;
        }
    }
}
