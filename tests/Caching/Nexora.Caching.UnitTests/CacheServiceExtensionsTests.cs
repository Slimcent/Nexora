using System.Net;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Nexora.Caching.Configuration;
using Nexora.Caching.Extensions;
using Nexora.Caching.Implementation;
using Nexora.Caching.Interfaces;
using StackExchange.Redis;
using Xunit;

namespace Nexora.Caching.UnitTests;

public class CacheServiceExtensionsTests
{
    [Fact]
    public void RegistersOneSingletonWithReferenceDefaultsAndNoRedis()
    {
        ServiceCollection services = new();
        services.AddApplicationCaching(new ConfigurationBuilder().Build());

        ServiceDescriptor descriptor = Assert.Single(services, registration => registration.ServiceType == typeof(ICacheService));
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();
        Assert.Same(provider.GetRequiredService<ICacheService>(), scope.ServiceProvider.GetRequiredService<ICacheService>());
        Assert.IsType<HybridCacheService>(provider.GetRequiredService<ICacheService>());
        Assert.Null(provider.GetService<IDistributedCache>());

        CacheOptions options = provider.GetRequiredService<IOptions<CacheOptions>>().Value;
        Assert.True(options.Enabled);
        Assert.False(options.DistributedEnabled);
        Assert.Equal(TimeSpan.FromMinutes(10), options.DefaultExpiration);
        Assert.Equal(TimeSpan.FromMinutes(2), options.DefaultLocalCacheExpiration);
        Assert.Equal("Redis", options.RedisConnectionStringName);
        Assert.Equal(TimeSpan.FromSeconds(1), options.RedisConnectTimeout);
        Assert.Equal(TimeSpan.FromSeconds(1), options.RedisOperationTimeout);
        Assert.Equal(1, options.RedisConnectRetry);
    }

    [Theory]
    [InlineData("DefaultExpiration", "00:00:00")]
    [InlineData("DefaultLocalCacheExpiration", "00:00:00")]
    [InlineData("DefaultLocalCacheExpiration", "00:11:00")]
    [InlineData("RedisConnectTimeout", "00:00:00")]
    [InlineData("RedisOperationTimeout", "00:00:00.0001")]
    [InlineData("RedisConnectRetry", "-1")]
    public void StartupValidationRejectsInvalidConfiguration(string property, string value)
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { [$"Caching:{property}"] = value }).Build();
        using ServiceProvider provider = new ServiceCollection().AddApplicationCaching(configuration).BuildServiceProvider();

        OptionsValidationException exception = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IStartupValidator>().Validate());

        Assert.Contains($"Caching:{property}", exception.Message);
    }

    [Fact]
    public void DistributedCachingRequiresAConnectionString()
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Caching:DistributedEnabled"] = "true" }).Build();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => new ServiceCollection().AddApplicationCaching(configuration));

        Assert.Contains("'Redis'", exception.Message);
    }

    [Fact]
    public void ConfiguresRedisWithoutOpeningAConnection()
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Caching:DistributedEnabled"] = "true",
            ["Caching:RedisConnectionStringName"] = "CacheBackend",
            ["Caching:RedisConnectTimeout"] = "00:00:03",
            ["Caching:RedisOperationTimeout"] = "00:00:05",
            ["Caching:RedisConnectRetry"] = "2",
            ["ConnectionStrings:CacheBackend"] = "localhost:6380"
        }).Build();

        using ServiceProvider provider = new ServiceCollection().AddApplicationCaching(configuration).BuildServiceProvider();
        provider.GetRequiredService<IStartupValidator>().Validate();
        Assert.IsAssignableFrom<RedisCache>(provider.GetRequiredService<IDistributedCache>());
        ConfigurationOptions redis = provider.GetRequiredService<IOptions<RedisCacheOptions>>().Value.ConfigurationOptions!;

        DnsEndPoint endpoint = Assert.IsType<DnsEndPoint>(Assert.Single(redis.EndPoints));
        Assert.Equal("localhost", endpoint.Host);
        Assert.Equal(6380, endpoint.Port);
        Assert.False(redis.AbortOnConnectFail);
        Assert.Equal(3000, redis.ConnectTimeout);
        Assert.Equal(5000, redis.SyncTimeout);
        Assert.Equal(5000, redis.AsyncTimeout);
        Assert.Equal(2, redis.ConnectRetry);
        Assert.Same(BacklogPolicy.FailFast, redis.BacklogPolicy);
    }
}