using System.Text.Json;

namespace FourD.Core;

public class FourDException : Exception
{
    public int? HttpStatusCode { get; init; }
    public int? FourDStatus { get; init; }
    public string? FourDErrorCode { get; init; }
    public string? CorrelationId { get; init; }
    public string? Operation { get; init; }
    public JsonElement? Payload { get; init; }

    public FourDException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class FourDTransportException : FourDException
{
    public Uri? RequestUri { get; init; }
    public bool IsTimeout { get; init; }
    public FourDTransportException(string message, Exception? inner, Uri? requestUri = null,
        string? correlationId = null, bool isTimeout = false) : base(message, inner)
    {
        RequestUri = requestUri;
        CorrelationId = correlationId;
        IsTimeout = isTimeout;
    }
}

public sealed class FourDAuthenticationException : FourDException
{
    public FourDAuthenticationException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class FourDSessionException : FourDException
{
    public FourDSessionException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class FourDPermissionException : FourDException
{
    public FourDPermissionException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class FourDNotFoundException : FourDException
{
    public FourDNotFoundException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class FourDValidationException : FourDException
{
    public IReadOnlyDictionary<string, string[]> FieldErrors { get; init; } =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
    public FourDValidationException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class FourDConflictException : FourDException
{
    public JsonElement? Local { get; init; }
    public JsonElement? Server { get; init; }
    public FourDConflictException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class FourDOfflineException : FourDException
{
    public FourDOfflineException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class FourDProtocolException : FourDException
{
    public FourDProtocolException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class FourDServerException : FourDException
{
    public FourDServerException(string message, Exception? inner = null) : base(message, inner) { }
}

public static class FourDErrorMapper
{
    public static FourDException FromResponse(FourDResponse response, string? operation = null)
    {
        JsonElement? payload = null;
        try
        {
            if (response.Body.Length > 0)
            {
                var root = response.Json;
                if (root.ValueKind != JsonValueKind.Undefined) payload = root;
            }
        }
        catch (Exception) { /* Preserve unknown payloads only when parseable. */ }

        int? fourDStatus = null;
        string? errorText = null;
        string? errorCode = null;
        if (payload is { ValueKind: JsonValueKind.Object } p)
        {
            if (FourDJson.TryGetProperty(p, FourDMetadata.Status, out var statusElement))
            {
                if (statusElement.ValueKind == JsonValueKind.Object)
                {
                    fourDStatus = (int?)FourDJson.GetInt64(statusElement, "status");
                    errorText = FourDJson.GetString(statusElement, "error") ?? FourDJson.GetString(statusElement, "message");
                    errorCode = FourDJson.GetString(statusElement, "code") ?? FourDJson.GetString(statusElement, "errorCode");
                }
                else if (statusElement.ValueKind == JsonValueKind.String &&
                         int.TryParse(statusElement.GetString(), out var s))
                {
                    fourDStatus = s;
                }
            }
            errorText ??= FourDJson.GetString(p, "__ERROR") ?? FourDJson.GetString(p, "error") ??
                          FourDJson.GetString(p, "message");
            errorCode ??= FourDJson.GetString(p, "errorCode") ?? FourDJson.GetString(p, "code");
        }

        var effective = fourDStatus ?? response.StatusCode;
        var message = $"4D request failed with HTTP {response.StatusCode}" +
                      (fourDStatus is not null ? $" (4D status {fourDStatus})" : "") +
                      (errorText is not null ? $": {errorText}" : ".");

        FourDException exception = effective switch
        {
            401 => new FourDAuthenticationException(message),
            403 => new FourDPermissionException(message),
            404 => new FourDNotFoundException(message),
            409 => new FourDConflictException(message),
            400 or 422 => new FourDValidationException(message),
            >= 500 => new FourDServerException(message),
            408 or 429 => new FourDTransportException(message, null, response.RequestUri, response.CorrelationId),
            _ when fourDStatus is >= 400 and < 500 => new FourDServerException(message),
            _ => new FourDProtocolException(message)
        };

        return exception switch
        {
            FourDTransportException => new FourDTransportException(message, null, response.RequestUri, response.CorrelationId)
            {
                HttpStatusCode = response.StatusCode, FourDStatus = fourDStatus,
                FourDErrorCode = errorCode, Operation = operation, Payload = payload
            },
            FourDAuthenticationException => new FourDAuthenticationException(message)
            {
                HttpStatusCode = response.StatusCode, FourDStatus = fourDStatus,
                FourDErrorCode = errorCode, CorrelationId = response.CorrelationId, Operation = operation, Payload = payload
            },
            FourDPermissionException => new FourDPermissionException(message)
            {
                HttpStatusCode = response.StatusCode, FourDStatus = fourDStatus,
                FourDErrorCode = errorCode, CorrelationId = response.CorrelationId, Operation = operation, Payload = payload
            },
            FourDNotFoundException => new FourDNotFoundException(message)
            {
                HttpStatusCode = response.StatusCode, FourDStatus = fourDStatus,
                FourDErrorCode = errorCode, CorrelationId = response.CorrelationId, Operation = operation, Payload = payload
            },
            FourDConflictException => new FourDConflictException(message)
            {
                HttpStatusCode = response.StatusCode, FourDStatus = fourDStatus,
                FourDErrorCode = errorCode, CorrelationId = response.CorrelationId, Operation = operation, Payload = payload
            },
            FourDValidationException => new FourDValidationException(message)
            {
                HttpStatusCode = response.StatusCode, FourDStatus = fourDStatus,
                FourDErrorCode = errorCode, CorrelationId = response.CorrelationId, Operation = operation, Payload = payload
            },
            FourDServerException => new FourDServerException(message)
            {
                HttpStatusCode = response.StatusCode, FourDStatus = fourDStatus,
                FourDErrorCode = errorCode, CorrelationId = response.CorrelationId, Operation = operation, Payload = payload
            },
            _ => new FourDProtocolException(message)
            {
                HttpStatusCode = response.StatusCode, FourDStatus = fourDStatus,
                FourDErrorCode = errorCode, CorrelationId = response.CorrelationId, Operation = operation, Payload = payload
            }
        };
    }
}
