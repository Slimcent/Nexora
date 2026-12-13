using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexora.Caching.Configuration;
using Nexora.Caching.Extensions;
using Nexora.Caching.Implementation;
using Nexora.Caching.Interfaces;
using Xunit;

namespace Nexora.Caching.UnitTests;

public class HybridCacheServiceTests
{
    [Fact]
    public async Task MissRunsFactoryOnceAndHitReusesResult()
    {
        using ServiceProvider provider = CreateProvider();
        ICacheService cache = provider.GetRequiredService<ICacheService>();
        using CancellationTokenSource cancellation = new();
        int calls = 0;
        ValueTask<int> Factory(CancellationToken token)
        {
            Assert.True(token.CanBeCanceled);
            return ValueTask.FromResult(++calls);
        }

        Assert.Equal(1, await cache.GetOrCreate("test:item", Factory, cancellationToken: cancellation.Token));
        Assert.Equal(1, await cache.GetOrCreate("test:item", Factory, cancellationToken: cancellation.Token));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task RemoveAndTagInvalidationReloadOnlyMatchingEntries()
    {
        using ServiceProvider provider = CreateProvider();
        ICacheService cache = provider.GetRequiredService<ICacheService>();
        CacheEntryOptions tagged = new() { Tags = ["test:group"] };
        await cache.Set("test:first", 1, tagged);
        await cache.Set("test:second", 2, tagged);
        await cache.Set("test:other", 3);
        static ValueTask<int> Load(CancellationToken _) => ValueTask.FromResult(10);

        Assert.Equal(1, await cache.GetOrCreate("test:first", Load, tagged));
        await cache.Remove("test:first");
        Assert.Equal(10, await cache.GetOrCreate("test:first", Load, tagged));
        Assert.Equal(2, await cache.GetOrCreate("test:second", Load, tagged));

        await cache.RemoveByTag("test:group");
        Assert.Equal(10, await cache.GetOrCreate("test:second", Load, tagged));
        Assert.Equal(20, await cache.GetOrCreate("test:first", _ => ValueTask.FromResult(20), tagged));
        Assert.Equal(3, await cache.GetOrCreate("test:other", Load));
    }

    [Fact]
    public async Task DisabledCachingRunsFactoryOnEveryReadAndIgnoresWrites()
    {
        using ServiceProvider provider = CreateProvider(enabled: false);
        ICacheService cache = provider.GetRequiredService<ICacheService>();
        int calls = 0;
        ValueTask<int> Load(CancellationToken _) => ValueTask.FromResult(++calls);

        await cache.Set("test:item", 42);
        Assert.Equal(1, await cache.GetOrCreate("test:item", Load));
        await cache.Remove("test:item");
        await cache.RemoveByTag("test:group");
        Assert.Equal(2, await cache.GetOrCreate("test:item", Load));
    }

    [Fact]
    public async Task LocalEntryExpiresAndReloads()
    {
        using ServiceProvider provider = CreateProvider();
        ICacheService cache = provider.GetRequiredService<ICacheService>();
        TimeSpan lifetime = TimeSpan.FromMilliseconds(30);
        CacheEntryOptions options = new() { Mode = CacheMode.Local, Expiration = lifetime, LocalCacheExpiration = lifetime };
        await cache.Set("test:expiring", 1, options);
        int result = 1;
        using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(5));
        while (result == 1)
        {
            await Task.Delay(lifetime, deadline.Token);
            result = await cache.GetOrCreate("test:expiring", _ => ValueTask.FromResult(2), options, deadline.Token);
        }

        Assert.Equal(2, result);
    }

    [Fact]
    public async Task LocalAndDistributedModesUseOnlyTheSelectedLayer()
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Caching:DistributedEnabled"] = "true",
            ["ConnectionStrings:Redis"] = "localhost:6380"
        }).Build();

        TestDistributedCache backend = new();
        ServiceCollection services = new();
        services.AddApplicationCaching(configuration);
        services.AddSingleton<IDistributedCache>(backend);
        using ServiceProvider provider = services.BuildServiceProvider();
        ICacheService cache = provider.GetRequiredService<ICacheService>();

        CacheEntryOptions local = new() { Mode = CacheMode.Local };
        await cache.Set("test:local", 1, local);
        Assert.Null(await backend.GetAsync("test:local"));
        Assert.Equal(1, await cache.GetOrCreate("test:local", _ => ValueTask.FromResult(2), local));

        CacheEntryOptions distributed = new() { Mode = CacheMode.Distributed };
        await cache.Set("test:distributed", 3, distributed);
        Assert.NotNull(await backend.GetAsync("test:distributed"));
        Assert.Equal(3, await cache.GetOrCreate("test:distributed", _ => ValueTask.FromResult(4), distributed));

        await backend.RemoveAsync("test:distributed");
        Assert.Equal(4, await cache.GetOrCreate("test:distributed", _ => ValueTask.FromResult(4), distributed));
    }

    [Fact]
    public async Task DistributedModeRequiresDistributedCaching()
    {
        using ServiceProvider provider = CreateProvider();
        ICacheService cache = provider.GetRequiredService<ICacheService>();
        CacheEntryOptions distributed = new() { Mode = CacheMode.Distributed };

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => cache.GetOrCreate<int>("test:item", _ => throw new NotSupportedException(), distributed).AsTask());
        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.Set("test:item", 1, distributed).AsTask());
    }

    [Fact]
    public async Task FactoryFailurePropagatesWithoutExecutingItAgain()
    {
        using ServiceProvider provider = CreateProvider();
        ICacheService cache = provider.GetRequiredService<ICacheService>();
        int calls = 0;
        InvalidOperationException expected = new("Factory failed.");

        InvalidOperationException actual = await Assert.ThrowsAsync<InvalidOperationException>(
            () => cache.GetOrCreate<int>("test:item", _ =>
            {
                calls++;
                return ValueTask.FromException<int>(expected);
            }).AsTask());

        Assert.Same(expected, actual);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData("Set")]
    [InlineData("Remove")]
    [InlineData("RemoveByTag")]
    public async Task MutationFailureIsLoggedWithoutExposingIdentifiersOrConfirmingInvalidation(string operation)
    {
        FailingCache underlying = new(new InvalidOperationException("backend included sensitive payload"));
        RecordingLogger logger = new();
        ICacheService cache = new HybridCacheService(underlying, Options.Create(new CacheOptions()), logger);

        await Mutate(cache, operation, CancellationToken.None);

        Assert.Equal(1, underlying.Attempts);
        Assert.Equal($"Cache operation {operation} failed with InvalidOperationException.", Assert.Single(logger.Errors));
    }

    [Theory]
    [InlineData("Set")]
    [InlineData("Remove")]
    [InlineData("RemoveByTag")]
    public async Task MutationCancellationPropagatesWithoutLoggingAnError(string operation)
    {
        using CancellationTokenSource cancellation = new();
        FailingCache underlying = new(new OperationCanceledException());
        RecordingLogger logger = new();
        ICacheService cache = new HybridCacheService(underlying, Options.Create(new CacheOptions()), logger);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Mutate(cache, operation, cancellation.Token).AsTask());
        Assert.Equal(cancellation.Token, underlying.ObservedToken);
        Assert.Empty(logger.Errors);
    }

    [Fact]
    public async Task CancelledReadDoesNotInvokeFactoryEvenWhenDisabled()
    {
        using ServiceProvider provider = CreateProvider(enabled: false);
        ICacheService cache = provider.GetRequiredService<ICacheService>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cache.GetOrCreate<int>(
            "test:item", _ => throw new NotSupportedException(), cancellationToken: new CancellationToken(true)).AsTask());
    }

    private static ServiceProvider CreateProvider(bool enabled = true)
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Caching:Enabled"] = enabled.ToString() }).Build();
        return new ServiceCollection().AddApplicationCaching(configuration).BuildServiceProvider();
    }

    private static ValueTask Mutate(ICacheService cache, string operation, CancellationToken token) => operation switch
    {
        "Set" => cache.Set("sensitive-key", 1, cancellationToken: token),
        "Remove" => cache.Remove("sensitive-key", token),
        "RemoveByTag" => cache.RemoveByTag("sensitive-tag", token),
        _ => throw new ArgumentOutOfRangeException(nameof(operation))
    };

    private sealed class TestDistributedCache : MemoryDistributedCache
    {
        public TestDistributedCache() : base(Options.Create(new MemoryDistributedCacheOptions()))
        {
        }
    }

    private sealed class FailingCache : HybridCache
    {
        private readonly Exception _exception;

        public FailingCache(Exception exception)
        {
            _exception = exception;
        }

        public int Attempts { get; private set; }

        public CancellationToken ObservedToken { get; private set; }

        public override ValueTask<T> GetOrCreateAsync<TState, T>(string key, TState state, Func<TState, CancellationToken, ValueTask<T>> factory,
            HybridCacheEntryOptions? options = null, IEnumerable<string>? tags = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public override ValueTask SetAsync<T>(string key, T value, HybridCacheEntryOptions? options = null, IEnumerable<string>? tags = null,
            CancellationToken cancellationToken = default) => Fail(cancellationToken);

        public override ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default) => Fail(cancellationToken);

        public override ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default) => Fail(cancellationToken);

        private ValueTask Fail(CancellationToken token)
        {
            Attempts++;
            ObservedToken = token;
            return ValueTask.FromException(_exception);
        }
    }

    private sealed class RecordingLogger : ILogger<HybridCacheService>
    {
        public List<string> Errors { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Assert.Equal(LogLevel.Error, logLevel);
            Assert.Null(exception);
            Errors.Add(formatter(state, exception));
        }
    }
}