
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using System.Text.Json;

namespace Shared.Application.Infrastructures.Authorization;

public static class AuthorizationRequestReader
{
    private const int MaximumRequestSize = 16 * 1024;
    private const int BufferThreshold = 4096;
    private const int MaximumJsonDepth = 8;

    public static bool TryReadQueryProperties(
        IQueryCollection query,
        IReadOnlyDictionary<string, bool> properties,
        out Dictionary<string, string?> values)
    {
        values = new Dictionary<string, string?>(
            StringComparer.OrdinalIgnoreCase);

        Dictionary<string, bool> requestedProperties = new(
            properties,
            StringComparer.OrdinalIgnoreCase);

        HashSet<string> seenProperties = new(
            StringComparer.OrdinalIgnoreCase);

        bool? usesPrefix = null;

        foreach (KeyValuePair<string, bool> property in requestedProperties)
        {
            values[property.Key] = null;
        }

        foreach (KeyValuePair<string, StringValues> parameter in query)
        {
            string key = parameter.Key;
            bool prefixed = false;

            if (key.StartsWith(
                    "request.",
                    StringComparison.OrdinalIgnoreCase))
            {
                prefixed = true;
                key = key["request.".Length..];
            }

            if (!requestedProperties.ContainsKey(key))
            {
                continue;
            }

            if (usesPrefix.HasValue &&
                usesPrefix.Value != prefixed)
            {
                return false;
            }

            usesPrefix = prefixed;

            if (parameter.Value.Count != 1)
            {
                return false;
            }

            if (!seenProperties.Add(key))
            {
                return false;
            }

            values[key] = parameter.Value[0];
        }

        foreach (KeyValuePair<string, bool> property in requestedProperties)
        {
            if (property.Value &&
                string.IsNullOrWhiteSpace(values[property.Key]))
            {
                return false;
            }
        }

        return true;
    }

    public static bool TryReadJsonProperties(
        JsonElement root,
        IReadOnlyDictionary<string, bool> properties,
        out Dictionary<string, string?> values)
    {
        values = new Dictionary<string, string?>(
            StringComparer.OrdinalIgnoreCase);

        if (root.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        Dictionary<string, bool> requestedProperties = new(
            properties,
            StringComparer.OrdinalIgnoreCase);

        HashSet<string> seenProperties = new(
            StringComparer.OrdinalIgnoreCase);

        foreach (KeyValuePair<string, bool> property in requestedProperties)
        {
            values[property.Key] = null;
        }

        foreach (JsonProperty property in root.EnumerateObject())
        {
            if (!requestedProperties.TryGetValue(
                    property.Name,
                    out bool required))
            {
                continue;
            }

            if (!seenProperties.Add(property.Name))
            {
                return false;
            }

            string? value;

            if (property.Value.ValueKind == JsonValueKind.String)
            {
                value = property.Value.GetString();
            }
            else if (!required &&
                     property.Value.ValueKind == JsonValueKind.Null)
            {
                value = null;
            }
            else
            {
                return false;
            }

            values[property.Name] = value;
        }

        foreach (KeyValuePair<string, bool> property in requestedProperties)
        {
            if (property.Value &&
                string.IsNullOrWhiteSpace(values[property.Key]))
            {
                return false;
            }
        }

        return true;
    }

    public static async Task<Dictionary<string, string?>?>
        ReadJsonBodyAsync(
            HttpRequest request,
            IReadOnlyDictionary<string, bool> properties,
            CancellationToken cancellationToken)
    {
        if (request.ContentLength > MaximumRequestSize ||
            request.ContentType?.StartsWith(
                "application/json",
                StringComparison.OrdinalIgnoreCase) != true)
        {
            return null;
        }

        try
        {
            bool alreadySeekable = request.Body.CanSeek;
            request.EnableBuffering(
                bufferThreshold: BufferThreshold,
                bufferLimit: MaximumRequestSize);

            // EnableBuffering leaves an already seekable body unchanged.
            using MemoryStream? boundedBody = alreadySeekable
                ? await ReadBoundedBodyAsync(request.Body, cancellationToken)
                : null;
            if (alreadySeekable && boundedBody is null)
            {
                return null;
            }

            using JsonDocument document =
                await JsonDocument.ParseAsync(
                    boundedBody ?? request.Body,
                    new JsonDocumentOptions
                    {
                        MaxDepth = MaximumJsonDepth
                    },
                    cancellationToken);

            bool success = TryReadJsonProperties(
                document.RootElement,
                properties,
                out Dictionary<string, string?> values);

            return success ? values : null;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (InvalidDataException)
        {
            return null;
        }
        finally
        {
            if (request.Body.CanSeek)
            {
                request.Body.Position = 0;
            }
        }
    }

    private static async Task<MemoryStream?> ReadBoundedBodyAsync(Stream body, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[MaximumRequestSize + 1];
        int length = await body.ReadAtLeastAsync(buffer, buffer.Length, false, cancellationToken);
        return length > MaximumRequestSize ? null : new MemoryStream(buffer, 0, length, writable: false);
    }
}