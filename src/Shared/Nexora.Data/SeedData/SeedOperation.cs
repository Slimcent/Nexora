using Nexora.Models.Configurations;

namespace Nexora.Data.SeedData;

internal sealed class SeedOperation
{
    internal SeedOperation((string Code, int Version) key, Func<SeedBatch, Seed, CancellationToken, Task> execute, params (string Code, int Version)[] dependencies)
    {
        Key = key;
        Execute = execute ?? throw new ArgumentNullException(nameof(execute));
        ArgumentNullException.ThrowIfNull(dependencies);
        Dependencies = Array.AsReadOnly(dependencies.ToArray());
    }

    internal (string Code, int Version) Key { get; }
    internal Func<SeedBatch, Seed, CancellationToken, Task> Execute { get; }
    internal IReadOnlyList<(string Code, int Version)> Dependencies { get; }
}