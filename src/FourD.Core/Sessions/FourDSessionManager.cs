using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace FourD.Core;

public sealed record FourDAuthResult
{
    public required FourDAuthenticationState State { get; init; }
    public FourDSession? Session { get; init; }
    public string? UserIdentity { get; init; }
    public JsonElement? UserInfo { get; init; }
    public string? StatusText { get; init; }
    public JsonElement? VerificationData { get; init; }
    public IReadOnlyList<string> RequiredVerifications { get; init; } = [];
    public string? ProfileName { get; init; }
}

/// <summary>
/// Owns cookie lifecycle for one profile/identity. Login is single-flight and session material is
/// persisted only through <see cref="IFourDSecureStore"/>.
/// </summary>
public sealed class FourDSessionManager : IAsyncDisposable
{
    private readonly FourDProfile _profile;
    private readonly IFourDTransport _transport;
    private readonly IFourDSecureStore _secureStore;
    private readonly IFourDDiagnostics _diagnostics;
    private readonly SemaphoreSlim _loginGate = new(1, 1);
    private readonly object _gate = new();
    private FourDSession? _session;
    private FourDCredentials? _credentials;
    private bool _disposed;

    public FourDSessionManager(FourDProfile profile, IFourDTransport transport,
        IFourDSecureStore? secureStore = null, IFourDDiagnostics? diagnostics = null)
    {
        _profile = profile;
        _transport = transport;
        _secureStore = secureStore ?? new InMemoryFourDSecureStore();
        _diagnostics = diagnostics ?? NullFourDDiagnostics.Instance;
    }

    public FourDAuthenticationState State { get; private set; } = FourDAuthenticationState.SignedOut;
    public FourDSession? Session { get { lock (_gate) return _session; } }
    public FourDAuthResult? LastResult { get; private set; }

    public event EventHandler<FourDAuthResult>? StateChanged;
    public event EventHandler<FourDSession?>? SessionChanged;
    public event EventHandler? SessionExpired;

    public string StorageKey => $"{_profile.Session.SecureStorageKeyPrefix}:{_profile.Name ?? _profile.ServerUri.Host}";

    public async Task<FourDSession?> RestoreAsync(CancellationToken cancellationToken = default)
    {
        if (_profile.Session.Persistence != FourDSessionPersistence.Secure) return null;
        var json = await _secureStore.GetAsync(StorageKey, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(json)) return null;
        FourDSession? session;
        try
        {
            session = JsonSerializer.Deserialize<FourDSession>(json, FourDJson.Options);
        }
        catch (JsonException)
        {
            await _secureStore.RemoveAsync(StorageKey, cancellationToken).ConfigureAwait(false);
            return null;
        }
        if (session is null || session.IsExpired())
        {
            await _secureStore.RemoveAsync(StorageKey, cancellationToken).ConfigureAwait(false);
            SetState(FourDAuthenticationState.SessionExpired, session, null);
            return null;
        }
        if (!string.Equals(session.ProfileName, _profile.Name, StringComparison.Ordinal))
            return null;
        lock (_gate) _session = session;
        SetState(FourDAuthenticationState.Authenticated, session,
            new FourDAuthResult { State = FourDAuthenticationState.Authenticated, Session = session,
                UserIdentity = session.UserIdentity, UserInfo = session.UserInfo, ProfileName = _profile.Name });
        return session;
    }

    public async Task<FourDAuthResult> SignInAsync(FourDCredentials credentials,
        CancellationToken cancellationToken = default)
    {
        _credentials = credentials;
        await _loginGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (State == FourDAuthenticationState.Authenticated && Session is { } existing && !existing.IsExpired())
            {
                return LastResult ?? new FourDAuthResult
                {
                    State = FourDAuthenticationState.Authenticated, Session = existing,
                    UserIdentity = existing.UserIdentity, UserInfo = existing.UserInfo, ProfileName = _profile.Name
                };
            }
            return await AuthenticateCoreAsync(credentials, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _loginGate.Release();
        }
    }

    /// <summary>Single-flight re-authentication used only for safe (idempotent) retries.</summary>
    public async Task<FourDAuthResult?> ReAuthenticateAsync(CancellationToken cancellationToken = default)
    {
        if (_credentials is null || _profile.Session.SingleFlightLogin is false) return null;
        var credentials = _credentials;
        await _loginGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Another caller may already have refreshed the session.
            if (State == FourDAuthenticationState.Authenticated && Session is { } existing && !existing.IsExpired())
                return LastResult;
            return await AuthenticateCoreAsync(credentials, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _loginGate.Release();
        }
    }

    private async Task<FourDAuthResult> AuthenticateCoreAsync(FourDCredentials credentials,
        CancellationToken cancellationToken)
    {
        SetState(FourDAuthenticationState.Authenticating, null, null);
        FourDRequest request;
        Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);

        switch (_profile.Authentication.Kind)
        {
            case FourDAuthenticationKind.Directory:
                request = new FourDRequest
                {
                    Method = HttpMethod.Post,
                    RelativePath = "$directory/login",
                    Timeout = _profile.Session.LoginTimeout
                };
                // Header names/encoding are provisional until captured fixtures confirm them.
                headers["4D-USERNAME"] = credentials.Username ?? credentials.Email ?? string.Empty;
                headers["4D-PASSWORD"] = credentials.Password ?? string.Empty;
                break;

            case FourDAuthenticationKind.Authentify:
                request = new FourDRequest
                {
                    Method = HttpMethod.Post,
                    RelativePath = _profile.Authentication.FunctionPath ?? "$catalog/authentify",
                    JsonBody = credentials.Payload ?? FourDJson.ToElement(new
                    {
                        username = credentials.Username,
                        email = credentials.Email,
                        password = credentials.Password
                    }),
                    Timeout = _profile.Session.LoginTimeout
                };
                break;

            case FourDAuthenticationKind.Custom when _profile.Authentication.CustomHeaders is not null:
                var custom = await _profile.Authentication.CustomHeaders(cancellationToken).ConfigureAwait(false);
                foreach (var (k, v) in custom) headers[k] = v;
                request = new FourDRequest
                {
                    Method = HttpMethod.Post,
                    RelativePath = _profile.Authentication.Endpoint ?? "$directory/login",
                    JsonBody = credentials.Payload,
                    Timeout = _profile.Session.LoginTimeout
                };
                break;

            case FourDAuthenticationKind.QMobileGuest:
            case FourDAuthenticationKind.QMobileEmail:
                throw new FourDProtocolException(
                    "QMobile authentication is not available: no captured mobile authentication fixture is registered.");

            default:
                throw new FourDProtocolException(
                    $"Authentication strategy '{_profile.Authentication.Kind}' is not implemented for the REST profile.");
        }

        var correlationId = Guid.NewGuid().ToString("N");
        var context = new FourDRequestContext
        {
            Profile = _profile,
            BaseUri = _profile.BaseUri,
            AuthenticationHeaders = headers,
            CorrelationId = correlationId,
            CancellationToken = cancellationToken
        };

        FourDResponse response;
        try
        {
            response = await _transport.SendAsync(request, context, cancellationToken).ConfigureAwait(false);
        }
        catch (FourDTransportException ex)
        {
            SetState(FourDAuthenticationState.Denied, null, new FourDAuthResult
            {
                State = FourDAuthenticationState.Denied, StatusText = ex.Message, ProfileName = _profile.Name
            });
            throw;
        }

        if (!response.IsSuccess)
        {
            var exception = FourDErrorMapper.FromResponse(response, "authentication");
            SetState(FourDAuthenticationState.Denied, null, new FourDAuthResult
            {
                State = FourDAuthenticationState.Denied, StatusText = exception.Message,
                ProfileName = _profile.Name
            });
            throw exception;
        }

        var body = response.Body.Length == 0 ? FourDJson.EmptyObject() : response.Json;
        string? userIdentity = null;
        JsonElement? userInfo = null;
        string? statusText = null;
        JsonElement? verificationData = null;
        List<string> requiredVerifications = [];

        if (body.ValueKind == JsonValueKind.Object)
        {
            userInfo = FourDJson.TryGetProperty(body, "userInfo", out var ui) ? ui.Clone() : null;
            userIdentity = FourDJson.GetString(body, "userIdentity") ?? FourDJson.GetString(body, "id") ??
                           FourDJson.GetString(body, "user") ??
                           credentials.Username ?? credentials.Email;
            statusText = FourDJson.GetString(body, "statusText") ?? FourDJson.GetString(body, "message") ??
                         FourDJson.GetString(body, "status");
            if (FourDJson.TryGetProperty(body, "verification", out var ver))
                verificationData = ver.Clone();
            else if (FourDJson.TryGetProperty(body, "verificationRequired", out var vr))
                verificationData = vr.Clone();
            if (FourDJson.TryGetProperty(body, "requiredVerifications", out var rv) &&
                rv.ValueKind == JsonValueKind.Array)
                requiredVerifications.AddRange(rv.EnumerateArray()
                    .Select(e => e.ValueKind == JsonValueKind.String ? e.GetString() ?? "" : e.ToString()));
        }

        string? cookieName = null;
        string? cookieValue = null;
        DateTimeOffset? expiresAt = null;
        foreach (var setCookie in response.SetCookies)
        {
            var parsed = ParseCookie(setCookie);
            if (parsed is null) continue;
            if (!IsSessionCookie(parsed.Value.Name, _profile.Session.CookieName))
                continue;
            cookieName = parsed.Value.Name;
            cookieValue = parsed.Value.Value;
            expiresAt = parsed.Value.Expires;
        }

        // Also accept a body-provided session token for exposed authentify() functions, marked provisional.
        if (cookieValue is null)
        {
            var token = FourDJson.GetString(body, "sessionCookie") ?? FourDJson.GetString(body, "sessionToken") ??
                        FourDJson.GetString(body, "token");
            if (!string.IsNullOrEmpty(token))
            {
                cookieName = _profile.Session.CookieName;
                cookieValue = token;
            }
        }

        if (cookieValue is null)
        {
            var result = new FourDAuthResult
            {
                State = FourDAuthenticationState.PendingVerification,
                UserIdentity = userIdentity, UserInfo = userInfo, StatusText = statusText,
                VerificationData = verificationData, RequiredVerifications = requiredVerifications,
                ProfileName = _profile.Name
            };
            SetState(FourDAuthenticationState.PendingVerification, null, result);
            return result;
        }

        var session = new FourDSession
        {
            Id = Guid.NewGuid().ToString("N"),
            ProfileName = _profile.Name ?? _profile.ServerUri.Host,
            CookieName = cookieName!,
            CookieValue = cookieValue,
            CreatedAt = DateTimeOffset.UtcNow,
            ExpiresAt = expiresAt,
            UserIdentity = userIdentity,
            UserInfo = userInfo,
            StatusText = statusText
        };

        lock (_gate) _session = session;
        if (_profile.Session.Persistence == FourDSessionPersistence.Secure)
            await _secureStore.SetAsync(StorageKey, JsonSerializer.Serialize(session, FourDJson.Options), cancellationToken)
                .ConfigureAwait(false);

        var success = new FourDAuthResult
        {
            State = FourDAuthenticationState.Authenticated,
            Session = session,
            UserIdentity = userIdentity,
            UserInfo = userInfo,
            StatusText = statusText,
            ProfileName = _profile.Name
        };
        SetState(FourDAuthenticationState.Authenticated, session, success);
        return success;
    }

    public async Task SignOutAsync(Func<CancellationToken, Task>? serverLogout = null,
        CancellationToken cancellationToken = default)
    {
        if (serverLogout is not null)
        {
            try { await serverLogout(cancellationToken).ConfigureAwait(false); }
            catch (Exception) { /* Local sign-out must still complete. */ }
        }
        lock (_gate)
        {
            _session = null;
            _credentials = null;
        }
        await _secureStore.RemoveAsync(StorageKey, cancellationToken).ConfigureAwait(false);
        SetState(FourDAuthenticationState.SignedOut, null, new FourDAuthResult
        {
            State = FourDAuthenticationState.SignedOut, ProfileName = _profile.Name
        });
    }

    /// <summary>Marks the session expired and raises events; used when the server rejects a cookie.</summary>
    public void MarkExpired()
    {
        var previous = Session;
        SetState(FourDAuthenticationState.SessionExpired, previous, new FourDAuthResult
        {
            State = FourDAuthenticationState.SessionExpired, Session = previous,
            ProfileName = _profile.Name
        });
        SessionExpired?.Invoke(this, EventArgs.Empty);
    }

    public void AcceptCookies(IReadOnlyList<string> setCookies)
    {
        if (setCookies.Count == 0) return;
        var current = Session;
        if (current is null) return;
        foreach (var setCookie in setCookies)
        {
            var parsed = ParseCookie(setCookie);
            if (parsed is null) continue;
            if (!IsSessionCookie(parsed.Value.Name, current.CookieName)) continue;
            var updated = current with { CookieValue = parsed.Value.Value, ExpiresAt = parsed.Value.Expires ?? current.ExpiresAt };
            lock (_gate) _session = updated;
            SessionChanged?.Invoke(this, updated);
            if (_profile.Session.Persistence == FourDSessionPersistence.Secure)
            {
                // Rotation persistence is best-effort; the caller's request is already authorized.
                _ = _secureStore.SetAsync(StorageKey, JsonSerializer.Serialize(updated, FourDJson.Options));
            }
        }
    }

    private void SetState(FourDAuthenticationState state, FourDSession? session, FourDAuthResult? result)
    {
        State = state;
        LastResult = result;
        _diagnostics.AuthenticationStateChanged(state, _profile.Name);
        if (result is not null) StateChanged?.Invoke(this, result);
        SessionChanged?.Invoke(this, session);
    }

    /// <summary>
    /// 4D 21.2 sends <c>4DSID_&lt;database&gt;</c> on REST sessions, while older/provisional
    /// documentation used <c>WASID4D</c>. A configured custom cookie name is still honored exactly.
    /// </summary>
    internal static bool IsSessionCookie(string name, string? preferred)
    {
        if (string.Equals(name, preferred, StringComparison.OrdinalIgnoreCase)) return true;
        return string.Equals(preferred, "WASID4D", StringComparison.OrdinalIgnoreCase) &&
               name.StartsWith("4DSID_", StringComparison.OrdinalIgnoreCase);
    }

    public static (string Name, string Value, DateTimeOffset? Expires)? ParseCookie(string setCookie)
    {
        if (string.IsNullOrWhiteSpace(setCookie)) return null;
        var parts = setCookie.Split(';');
        var first = parts[0];
        var eq = first.IndexOf('=');
        if (eq <= 0) return null;
        var name = first[..eq].Trim();
        var value = first[(eq + 1)..].Trim();
        DateTimeOffset? expires = null;
        foreach (var part in parts.Skip(1))
        {
            var kv = part.Split('=', 2);
            if (kv.Length != 2) continue;
            var key = kv[0].Trim();
            var val = kv[1].Trim();
            if (key.Equals("expires", StringComparison.OrdinalIgnoreCase) &&
                DateTimeOffset.TryParse(val, out var parsed))
                expires = parsed.ToUniversalTime();
            else if (key.Equals("max-age", StringComparison.OrdinalIgnoreCase) &&
                     int.TryParse(val, out var seconds))
                expires = DateTimeOffset.UtcNow.AddSeconds(seconds);
        }
        return (name, value, expires);
    }

    public ValueTask DisposeAsync()
    {
        if (_disposed) return ValueTask.CompletedTask;
        _disposed = true;
        _loginGate.Dispose();
        return ValueTask.CompletedTask;
    }
}
