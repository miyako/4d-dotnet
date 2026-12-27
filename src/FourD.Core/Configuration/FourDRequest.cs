using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FourD.Core;

/// <summary>A raw or high-level 4D REST request. It still passes through session, security and diagnostics.</summary>
public sealed record FourDRequest
{
    public required HttpMethod Method { get; init; }
    public required string RelativePath { get; init; }
    public JsonElement? JsonBody { get; init; }
    public byte[]? RawBody { get; init; }
    public string? ContentType { get; init; }
    public IReadOnlyDictionary<string, string> Headers { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyDictionary<string, string?> Query { get; init; } =
        new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
    /// <summary>Optional content factory for streams such as uploads.</summary>
    public Func<HttpContent>? ContentFactory { get; init; }
    public bool IsIdempotent { get; init; }
    public TimeSpan? Timeout { get; init; }

    public static FourDRequest Get(string relativePath) =>
        new() { Method = HttpMethod.Get, RelativePath = relativePath, IsIdempotent = true };

    public static FourDRequest Post(string relativePath, object? body = null) =>
        new() { Method = HttpMethod.Post, RelativePath = relativePath, JsonBody = body is null ? null : FourDJson.ToElement(body) };

    public static FourDRequest Put(string relativePath, object? body = null) =>
        new() { Method = HttpMethod.Put, RelativePath = relativePath, JsonBody = body is null ? null : FourDJson.ToElement(body) };

    public static FourDRequest Patch(string relativePath, object? body = null) =>
        new() { Method = HttpMethod.Patch, RelativePath = relativePath, JsonBody = body is null ? null : FourDJson.ToElement(body) };

    public static FourDRequest Delete(string relativePath, object? body = null) =>
        new() { Method = HttpMethod.Delete, RelativePath = relativePath, JsonBody = body is null ? null : FourDJson.ToElement(body) };

    public FourDRequest WithHeader(string name, string value)
    {
        var h = new Dictionary<string, string>(Headers, StringComparer.OrdinalIgnoreCase) { [name] = value };
        return this with { Headers = h };
    }

    public FourDRequest WithQuery(string name, string? value)
    {
        var q = new Dictionary<string, string?>(Query, StringComparer.OrdinalIgnoreCase) { [name] = value };
        return this with { Query = q };
    }
}

public sealed record FourDRequestContext
{
    public required FourDProfile Profile { get; init; }
    public required Uri BaseUri { get; init; }
    public string? CookieHeader { get; init; }
    public IReadOnlyDictionary<string, string> AuthenticationHeaders { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public required string CorrelationId { get; init; }
    public FourDContext? Snapshot { get; init; }
    public CancellationToken CancellationToken { get; init; }
}

public sealed record FourDResponse
{
    public int StatusCode { get; init; }
    public required Uri RequestUri { get; init; }
    public byte[] Body { get; init; } = [];
    public string? ContentType { get; init; }
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Headers { get; init; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<string> SetCookies { get; init; } = [];
    public string? CorrelationId { get; init; }
    public bool IsSuccess => StatusCode is >= 200 and < 300;
    public JsonElement Json => FourDJson.Parse(Body);
    public string? Text => Body.Length == 0 ? null : System.Text.Encoding.UTF8.GetString(Body);
}

public interface IFourDTransport
{
    Task<FourDResponse> SendAsync(FourDRequest request, FourDRequestContext context, CancellationToken cancellationToken = default);
}

public sealed class FourDRetryPolicy
{
    public int MaxRetries { get; init; } = 2;
    public TimeSpan InitialDelay { get; init; } = TimeSpan.FromMilliseconds(200);
    public TimeSpan MaxDelay { get; init; } = TimeSpan.FromSeconds(5);
    public Func<int, bool> ShouldRetryStatus { get; init; } = status => status is 408 or 429 or >= 500;

    public bool IsRetryable(FourDRequest request, int statusCode) =>
        request.IsIdempotent && MaxRetries > 0 && ShouldRetryStatus(statusCode);

    public TimeSpan DelayFor(int attempt)
    {
        var ms = Math.Min(MaxDelay.TotalMilliseconds, InitialDelay.TotalMilliseconds * Math.Pow(2, attempt));
        return TimeSpan.FromMilliseconds(ms + Random.Shared.Next(0, 50));
    }
}
