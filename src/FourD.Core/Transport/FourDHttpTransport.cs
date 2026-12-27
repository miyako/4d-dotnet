using System.Collections;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace FourD.Core;

/// <summary>The only HTTP sender in the SDK. Produces redacted diagnostics.</summary>
public sealed class HttpFourDTransport : IFourDTransport, IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly bool _ownsClient;
    private readonly IFourDDiagnostics _diagnostics;

    public HttpFourDTransport(HttpClient? httpClient = null, IFourDDiagnostics? diagnostics = null)
    {
        _ownsClient = httpClient is null;
        _httpClient = httpClient ?? new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        });
        _diagnostics = diagnostics ?? NullFourDDiagnostics.Instance;
    }

    public async Task<FourDResponse> SendAsync(FourDRequest request, FourDRequestContext context,
        CancellationToken cancellationToken = default)
    {
        var uri = FourDUri.Build(context.BaseUri, request.RelativePath, request.Query);
        using var message = new HttpRequestMessage(request.Method, uri);

        if (context.CookieHeader is { Length: > 0 })
            message.Headers.TryAddWithoutValidation("Cookie", context.CookieHeader);

        foreach (var (name, value) in context.Profile.Headers)
            message.Headers.TryAddWithoutValidation(name, value);

        foreach (var (name, value) in context.AuthenticationHeaders)
            message.Headers.TryAddWithoutValidation(name, value);

        foreach (var (name, value) in request.Headers)
            message.Headers.TryAddWithoutValidation(name, value);

        message.Headers.TryAddWithoutValidation("X-4D-Correlation-Id", context.CorrelationId);

        if (request.ContentFactory is not null)
        {
            message.Content = request.ContentFactory();
        }
        else if (request.RawBody is not null)
        {
            message.Content = new ByteArrayContent(request.RawBody);
            if (request.ContentType is not null)
                message.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(request.ContentType);
        }
        else if (request.JsonBody is not null)
        {
            var json = request.JsonBody.Value.GetRawText();
            message.Content = new StringContent(json, Encoding.UTF8, request.ContentType ?? "application/json");
        }

        var timeout = request.Timeout ?? context.Profile.RequestTimeout;
        using var timeoutCts = timeout > TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
            : null;
        if (timeoutCts is not null) timeoutCts.CancelAfter(timeout);

        var token = timeoutCts?.Token ?? cancellationToken;
        _diagnostics.RequestStarted(request.Method.Method, uri, context.CorrelationId);

        try
        {
            using var response = await _httpClient.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, token)
                .ConfigureAwait(false);
            var body = await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
            var headers = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var h in response.Headers)
                headers[h.Key] = h.Value.ToArray();
            foreach (var h in response.Content.Headers)
                headers[h.Key] = h.Value.ToArray();
            var cookies = response.Headers.TryGetValues("Set-Cookie", out var values)
                ? values.ToArray()
                : [];

            _diagnostics.ResponseReceived((int)response.StatusCode, uri, context.CorrelationId);
            return new FourDResponse
            {
                StatusCode = (int)response.StatusCode,
                RequestUri = uri,
                Body = body,
                ContentType = response.Content.Headers.ContentType?.ToString(),
                Headers = headers,
                SetCookies = cookies,
                CorrelationId = context.CorrelationId
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            throw new FourDTransportException($"Request to {uri} timed out.", ex, uri,
                context.CorrelationId, isTimeout: true);
        }
        catch (HttpRequestException ex)
        {
            throw new FourDTransportException($"Transport failure for {uri}: {ex.Message}", ex, uri, context.CorrelationId);
        }
    }

    public void Dispose()
    {
        if (_ownsClient) _httpClient.Dispose();
    }
}

public static class FourDUri
{
    public static Uri Build(Uri baseUri, string relativePath, IReadOnlyDictionary<string, string?>? query = null)
    {
        if (Uri.TryCreate(relativePath, UriKind.Absolute, out var absolute))
        {
            if (!string.Equals(absolute.Scheme, baseUri.Scheme, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(absolute.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase) ||
                absolute.Port != baseUri.Port)
                throw new InvalidOperationException(
                    "Absolute request URIs must be same-origin as the profile server to prevent credential leakage.");
            if (query is not null && query.Count > 0 && absolute.Query.Length == 0)
                return AppendQuery(absolute, query);
            return absolute;
        }

        var root = baseUri.AbsoluteUri.EndsWith('/') ? baseUri.AbsoluteUri : baseUri.AbsoluteUri + "/";
        var builder = new UriBuilder(new Uri(new Uri(root), relativePath.TrimStart('/')));
        if (query is { Count: > 0 })
        {
            var parts = new List<string>();
            foreach (var (key, value) in query)
            {
                if (value is null) continue;
                parts.Add(Uri.EscapeDataString(key) + "=" + Uri.EscapeDataString(value));
            }
            if (parts.Count > 0) builder.Query = string.Join("&", parts);
        }
        return builder.Uri;
    }

    private static Uri AppendQuery(Uri uri, IReadOnlyDictionary<string, string?> query)
    {
        var b = new UriBuilder(uri);
        var parts = new List<string>();
        var existing = b.Query.TrimStart('?');
        if (existing.Length > 0) parts.Add(existing);
        foreach (var (key, value) in query)
        {
            if (value is null) continue;
            parts.Add(Uri.EscapeDataString(key) + "=" + Uri.EscapeDataString(value));
        }
        b.Query = string.Join("&", parts);
        return b.Uri;
    }

    /// <summary>Builds ORDA query parameters. Parameters are JSON-encoded; filter stays raw.</summary>
    public static Dictionary<string, string?> QueryOptions(FourDQuery query)
    {
        var options = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(query.Filter)) options["$filter"] = query.Filter;
        if (query.Parameters.Count > 0)
            options["$params"] = JsonSerializer.Serialize(query.Parameters, FourDJson.Options);
        if (!string.IsNullOrEmpty(query.OrderBy)) options["$orderby"] = query.OrderBy;
        if (query.Skip is not null) options["$skip"] = query.Skip.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (query.Limit is not null) options["$limit"] = query.Limit.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        else if (query.Top is not null) options["$top"] = query.Top.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (query.Attributes.Count > 0) options["$attributes"] = string.Join(",", query.Attributes);
        if (query.Expand.Count > 0) options["$expand"] = string.Join(",", query.Expand);
        if (query.Distinct is not null) options["$distinct"] = query.Distinct.Value ? "true" : "false";
        if (!string.IsNullOrEmpty(query.Compute)) options["$compute"] = query.Compute;
        if (query.AsArray is not null) options["$asArray"] = query.AsArray.Value ? "true" : "false";
        if (query.QueryPlan is not null) options["$queryplan"] = query.QueryPlan.Value ? "true" : "false";
        if (query.QueryPath is not null) options["$querypath"] = query.QueryPath.Value ? "true" : "false";
        foreach (var (key, value) in query.RawOptions) options[key] = value;
        return options;
    }
}
