using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Caching.Configuration;
using Nexora.Caching.Implementation;
using Nexora.Caching.Interfaces;
using StackExchange.Redis;

namespace Nexora.Caching.Extensions;

public static class CacheServiceExtensions
{
    public static IServiceCollection AddApplicationCaching(this IServiceCollection services, IConfiguration configuration)
    {
        IConfigurationSection cacheSection = configuration.GetSection(CacheOptions.SectionName);

        services.AddLogging();

        services.AddOptions<CacheOptions>().Bind(cacheSection)
            .Validate(options => options.DefaultExpiration > TimeSpan.Zero,
                "Caching:DefaultExpiration must be greater than zero.")
            .Validate(options => options.DefaultLocalCacheExpiration > TimeSpan.Zero,
                "Caching:DefaultLocalCacheExpiration must be greater than zero.")
            .Validate(options => options.DefaultLocalCacheExpiration <= options.DefaultExpiration,
                "Caching:DefaultLocalCacheExpiration cannot be greater than DefaultExpiration.")
            .Validate(options => options.RedisConnectTimeout.TotalMilliseconds is >= 1 and <= int.MaxValue,
                "Caching:RedisConnectTimeout must be between 1 and 2147483647 milliseconds.")
            .Validate(options => options.RedisOperationTimeout.TotalMilliseconds is >= 1 and <= int.MaxValue,
                "Caching:RedisOperationTimeout must be between 1 and 2147483647 milliseconds.")
            .Validate(options => options.RedisConnectRetry >= 0,
                "Caching:RedisConnectRetry cannot be negative.")
            .ValidateOnStart();

        CacheOptions cacheOptions = cacheSection.Get<CacheOptions>() ?? new CacheOptions();

        if (cacheOptions.DistributedEnabled)
        {
            string? redisConnectionString = configuration.GetConnectionString(cacheOptions.RedisConnectionStringName);

            if (string.IsNullOrWhiteSpace(redisConnectionString))
            {
                throw new InvalidOperationException($"Redis is enabled but connection string '{cacheOptions.RedisConnectionStringName}' was not found.");
            }

            ConfigurationOptions redisConfiguration;
            try
            {
                redisConfiguration = ConfigurationOptions.Parse(redisConnectionString);
            }
            catch (ArgumentException)
            {
                throw new InvalidOperationException("The configured Redis connection string is invalid.");
            }

            redisConfiguration.AbortOnConnectFail = false;
            redisConfiguration.ConnectTimeout = (int)cacheOptions.RedisConnectTimeout.TotalMilliseconds;
            redisConfiguration.SyncTimeout = (int)cacheOptions.RedisOperationTimeout.TotalMilliseconds;
            redisConfiguration.AsyncTimeout = (int)cacheOptions.RedisOperationTimeout.TotalMilliseconds;
            redisConfiguration.ConnectRetry = cacheOptions.RedisConnectRetry;
            redisConfiguration.BacklogPolicy = BacklogPolicy.FailFast;

            services.AddStackExchangeRedisCache(options =>
            {
                options.ConfigurationOptions = redisConfiguration;
            });
        }

        services.AddHybridCache(options =>
        {
            options.DefaultEntryOptions = new HybridCacheEntryOptions
            {
                Expiration = cacheOptions.DefaultExpiration,
                LocalCacheExpiration = cacheOptions.DefaultLocalCacheExpiration
            };
        });

        services.AddSingleton<ICacheService, HybridCacheService>();

        return services;
    }
}