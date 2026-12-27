using Microsoft.Extensions.Logging;

namespace FourD.Core;

public interface IFourDDiagnostics
{
    void RequestStarted(string method, Uri uri, string correlationId);
    void ResponseReceived(int statusCode, Uri uri, string correlationId);
    void AuthenticationStateChanged(FourDAuthenticationState state, string? profileName);
    void Redacted(string message, string correlationId);
}

public sealed class NullFourDDiagnostics : IFourDDiagnostics
{
    public static NullFourDDiagnostics Instance { get; } = new();
    public void RequestStarted(string method, Uri uri, string correlationId) { }
    public void ResponseReceived(int statusCode, Uri uri, string correlationId) { }
    public void AuthenticationStateChanged(FourDAuthenticationState state, string? profileName) { }
    public void Redacted(string message, string correlationId) { }
}

public sealed class LoggerFourDDiagnostics : IFourDDiagnostics
{
    private readonly ILogger _logger;
    public LoggerFourDDiagnostics(ILogger logger) => _logger = logger;
    public void RequestStarted(string method, Uri uri, string correlationId) =>
        _logger.LogDebug("FourD {Method} {Path} correlation={CorrelationId}", method, uri.AbsolutePath, correlationId);
    public void ResponseReceived(int statusCode, Uri uri, string correlationId) =>
        _logger.LogDebug("FourD {StatusCode} {Path} correlation={CorrelationId}", statusCode, uri.AbsolutePath, correlationId);
    public void AuthenticationStateChanged(FourDAuthenticationState state, string? profileName) =>
        _logger.LogInformation("FourD auth state {State} profile={Profile}", state, profileName);
    public void Redacted(string message, string correlationId) =>
        _logger.LogWarning("FourD {Message} correlation={CorrelationId}", message, correlationId);
}

public static class FourDRedaction
{
    private static readonly string[] SensitiveHeaderNames =
    [
        "Authorization", "Cookie", "Set-Cookie", "4D-PASSWORD", "4D-USERNAME", "X-4D-Session"
    ];

    public static bool IsSensitiveHeader(string name) =>
        SensitiveHeaderNames.Any(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));

    public static string HeaderForLog(string name, string value) =>
        IsSensitiveHeader(name) ? "[REDACTED]" : value;
}
