using Microsoft.Extensions.Configuration.Memory;

namespace Nexora.Api.Extensions;

internal static class LocalConfigurationExtensions
{
    internal static void AddLocalEnvironment(this WebApplicationBuilder builder)
    {
        string path = Path.Combine(builder.Environment.ContentRootPath, ".env");
        if (!builder.Environment.IsDevelopment() || !File.Exists(path))
        {
            return;
        }

        Dictionary<string, string?> values = new(StringComparer.OrdinalIgnoreCase);
        int lineNumber = 0;
        foreach (string line in File.ReadLines(path))
        {
            lineNumber++;
            string entry = line.Trim();
            if (entry.Length == 0 || entry.StartsWith('#'))
            {
                continue;
            }

            int separator = entry.IndexOf('=');
            if (separator <= 0 || string.IsNullOrWhiteSpace(entry[..separator]))
            {
                throw new InvalidOperationException($"Invalid local environment setting on line {lineNumber} of .env.");
            }

            string key = entry[..separator].Trim().Replace("__", ":", StringComparison.Ordinal);
            values[key] = entry[(separator + 1)..].Trim();
        }

        builder.Configuration.Sources.Insert(0, new MemoryConfigurationSource { InitialData = values });
    }
}