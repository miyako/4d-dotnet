using System.Text.RegularExpressions;

namespace FourD.Maui;

public sealed record FourDWebViewMessage(string Type, string Body);

/// <summary>
/// Verified-only bridge for the official 4D mobile WebView contract. Origins are restricted and
/// log output is redacted. Real message formats must be confirmed by captured fixtures.
/// </summary>
public sealed class FourDWebViewBridge
{
    private readonly HashSet<string> _allowedOrigins;
    private readonly IFourDDiagnostics _diagnostics;
    private readonly string _correlationPrefix = Guid.NewGuid().ToString("N")[..8];

    public FourDWebViewBridge(IEnumerable<Uri> allowedOrigins, IFourDDiagnostics? diagnostics = null)
    {
        _allowedOrigins = allowedOrigins.Select(o => o.GetLeftPart(UriPartial.Authority))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        _diagnostics = diagnostics ?? NullFourDDiagnostics.Instance;
    }

    public event EventHandler? DismissRequested;
    public event EventHandler<string>? StatusChanged;

    public void HandleMessage(string origin, string message)
    {
        var normalizedOrigin = new Uri(origin).GetLeftPart(UriPartial.Authority);
        if (!_allowedOrigins.Contains(normalizedOrigin))
            throw new InvalidOperationException($"Untrusted WebView origin '{origin}'.");

        message = message.Trim();
        if (message.StartsWith("$4d.mobile.dismiss", StringComparison.OrdinalIgnoreCase))
        {
            DismissRequested?.Invoke(this, EventArgs.Empty);
            return;
        }
        var status = Regex.Match(message, @"^\$4d\.mobile\.status\((.*)\)$", RegexOptions.Singleline);
        if (status.Success)
        {
            StatusChanged?.Invoke(this, Unquote(status.Groups[1].Value));
            return;
        }
        var log = Regex.Match(message, @"^\$4d\.mobile\.logger\((.*)\)$", RegexOptions.Singleline);
        if (log.Success)
        {
            _diagnostics.Redacted($"WebView log: {Unquote(log.Groups[1].Value)}", _correlationPrefix);
            return;
        }
        _diagnostics.Redacted("Ignored unknown WebView bridge message.", _correlationPrefix);
    }

    private static string Unquote(string value)
    {
        value = value.Trim();
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
            return value[1..^1];
        return value;
    }
}
