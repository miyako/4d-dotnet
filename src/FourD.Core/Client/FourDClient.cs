using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace FourD.Core;

public interface IFourDClient : IAsyncDisposable
{
    FourDProfile Profile { get; }
    IFourDSession? Session { get; }
    IFourDContextAccessor Context { get; }
    IFourDCatalog Catalog { get; }
    IFourDDataClass DataClass(string name);
    IFourDSingleton Singleton(string name);
    Uri BuildUri(string relativePath);
    Task<JsonElement> SendAsync(FourDRequest request, CancellationToken cancellationToken = default);
    Task<FourDUploadedFile> UploadAsync(Stream stream, string fileName, string? contentType = null,
        CancellationToken cancellationToken = default);
    Task<FourDMediaContent> DownloadAsync(string relativeOrAbsoluteUrl,
        CancellationToken cancellationToken = default);
}

public sealed class FourDClient : IFourDClient
{
    private readonly IFourDTransport _transport;
    private readonly FourDSessionManager _sessionManager;
    private readonly FourDContextAccessor _contextAccessor;
    private readonly IFourDDiagnostics _diagnostics;
    private readonly FourDRetryPolicy _retryPolicy;
    private readonly HttpFourDTransport? _ownedTransport;
    private bool _disposed;

    public FourDClient(FourDProfile profile, IFourDTransport? transport = null,
        IFourDSecureStore? secureStore = null, IFourDDiagnostics? diagnostics = null,
        IFourDContextAccessor? context = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        profile.Validate();
        Profile = profile;
        _diagnostics = diagnostics ?? NullFourDDiagnostics.Instance;
        if (transport is null)
        {
            _ownedTransport = new HttpFourDTransport(diagnostics: _diagnostics);
            transport = _ownedTransport;
        }
        _transport = transport;
        _sessionManager = new FourDSessionManager(profile, transport, secureStore, _diagnostics);
        _contextAccessor = context as FourDContextAccessor ?? new FourDContextAccessor(profile);
        _retryPolicy = new FourDRetryPolicy
        {
            MaxRetries = profile.MaxRetries,
            InitialDelay = profile.InitialRetryDelay
        };
        _sessionManager.SessionChanged += (_, session) => _contextAccessor.UpdateSession(session);
        _sessionManager.StateChanged += (_, result) =>
        {
            if (result.Session is not null) _contextAccessor.UpdateSession(result.Session);
            else if (result.State is FourDAuthenticationState.SignedOut) _contextAccessor.UpdateSession(null);
        };
        Catalog = new FourDCatalogService((request, ct) => SendAsync(request, ct));
    }

    public FourDProfile Profile { get; }
    public IFourDSession? Session => _sessionManager.Session;
    public IFourDContextAccessor Context => _contextAccessor;
    public IFourDCatalog Catalog { get; }
    public FourDSessionManager SessionManager => _sessionManager;
    public IFourDTransport Transport => _transport;

    public FourDDataClass DataClass(string name) => new(this, name);
    IFourDDataClass IFourDClient.DataClass(string name) => new FourDDataClass(this, name);
    public IFourDSingleton Singleton(string name) => new FourDSingleton(this, name);

    public Uri BuildUri(string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        return FourDUri.Build(Profile.BaseUri, relativePath);
    }

    internal Task<JsonElement> SendInternalAsync(FourDRequest request, CancellationToken ct) => SendAsync(request, ct);

    public async Task<JsonElement> SendAsync(FourDRequest request, CancellationToken cancellationToken = default)
    {
        var response = await SendResponseAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.Body.Length == 0) return FourDJson.EmptyObject();
        var root = response.Json;
        if (root.ValueKind == JsonValueKind.Object &&
            FourDJson.TryGetProperty(root, FourDMetadata.Status, out var status))
        {
            int? statusCode = null;
            if (status.ValueKind == JsonValueKind.Object)
                statusCode = (int?)FourDJson.GetInt64(status, "status");
            else if (status.ValueKind == JsonValueKind.Number && status.TryGetInt32(out var n))
                statusCode = n;
            if (statusCode is >= 400)
                throw FourDErrorMapper.FromResponse(response, request.RelativePath);
        }
        return root;
    }

    public async Task<FourDResponse> SendResponseAsync(FourDRequest request,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(request);

        var snapshot = _contextAccessor.CreateSnapshot(Profile.Name);
        var attempt = 0;
        var reauthAttempted = false;
        FourDRequest effective = request;

        while (true)
        {
            var session = _sessionManager.Session;
            var context = new FourDRequestContext
            {
                Profile = Profile,
                BaseUri = Profile.BaseUri,
                CookieHeader = session is not null && !session.IsExpired() ? session.CookieHeader : null,
                CorrelationId = snapshot.CorrelationId,
                Snapshot = snapshot,
                CancellationToken = cancellationToken
            };

            var response = await _transport.SendAsync(effective, context, cancellationToken).ConfigureAwait(false);

            if (response.IsSuccess)
            {
                _sessionManager.AcceptCookies(response.SetCookies);
                return response;
            }

            if (response.StatusCode == 401)
            {
                if (Profile.Session.RetryOnceOnUnauthorized && effective.IsIdempotent && !reauthAttempted)
                {
                    reauthAttempted = true;
                    var reauth = await _sessionManager.ReAuthenticateAsync(cancellationToken).ConfigureAwait(false);
                    if (reauth?.State == FourDAuthenticationState.Authenticated)
                        continue;
                }
                _sessionManager.MarkExpired();
            }

            if (_retryPolicy.IsRetryable(effective, response.StatusCode) && attempt < _retryPolicy.MaxRetries)
            {
                var delay = _retryPolicy.DelayFor(attempt++);
                _diagnostics.Redacted($"Retrying {request.Method} {request.RelativePath} after HTTP {response.StatusCode}.",
                    snapshot.CorrelationId);
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                continue;
            }

            throw FourDErrorMapper.FromResponse(response, request.RelativePath);
        }
    }

    public async Task<FourDUploadedFile> UploadAsync(Stream stream, string fileName,
        string? contentType = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        var form = new MultipartFormDataContent();
        var content = new StreamContent(stream);
        if (!string.IsNullOrWhiteSpace(contentType))
            content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        form.Add(content, "file", fileName);

        var request = new FourDRequest
        {
            Method = HttpMethod.Post,
            RelativePath = "$upload",
            Query = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["$rawPict"] = "true" },
            ContentFactory = () => form
        };
        var response = await SendResponseAsync(request, cancellationToken).ConfigureAwait(false);
        var root = response.Body.Length == 0 ? FourDJson.EmptyObject() : response.Json;
        var id = FourDJson.GetString(root, "ID") ?? FourDJson.GetString(root, "id") ??
                 FourDJson.GetString(root, "__KEY");
        var size = FourDJson.GetInt64(root, "size") ?? FourDJson.GetInt64(root, "sizeInBytes") ?? 0;
        return new FourDUploadedFile
        {
            Id = id, FileName = FourDJson.GetString(root, "fileName") ?? fileName,
            ContentType = FourDJson.GetString(root, "contentType") ?? contentType,
            Size = size, Raw = root
        };
    }

    public async Task<FourDMediaContent> DownloadAsync(string relativeOrAbsoluteUrl,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativeOrAbsoluteUrl);
        Uri uri;
        if (Uri.TryCreate(relativeOrAbsoluteUrl, UriKind.Absolute, out var absolute))
        {
            var origin = new Uri(Profile.BaseUri.GetLeftPart(UriPartial.Authority));
            if (!Profile.AllowCrossOriginMedia &&
                !string.Equals(absolute.GetLeftPart(UriPartial.Authority), origin.AbsoluteUri,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    "Cross-origin media downloads are disabled; refusing to send credentials to another origin.");
            uri = absolute;
        }
        else
        {
            uri = BuildUri(relativeOrAbsoluteUrl);
        }

        var request = new FourDRequest
        {
            Method = HttpMethod.Get,
            RelativePath = uri.AbsoluteUri,
            IsIdempotent = true
        };
        var response = await SendResponseAsync(request, cancellationToken).ConfigureAwait(false);
        string? fileName = null;
        if (response.Headers.TryGetValue("Content-Disposition", out var dispositions))
        {
            var header = dispositions.FirstOrDefault();
            if (header is not null)
            {
                var star = header.IndexOf("filename*=", StringComparison.OrdinalIgnoreCase);
                if (star >= 0)
                {
                    var raw = header[(star + "filename*=".Length)..].Split(';')[0].Trim();
                    var idx = raw.IndexOf("''", StringComparison.Ordinal);
                    raw = idx >= 0 ? raw[(idx + 2)..] : raw;
                    try { fileName = Uri.UnescapeDataString(raw.Trim('"')); } catch { fileName = raw.Trim('"'); }
                }
                else
                {
                    var plain = header.IndexOf("filename=", StringComparison.OrdinalIgnoreCase);
                    if (plain >= 0)
                        fileName = header[(plain + "filename=".Length)..].Split(';')[0].Trim().Trim('"');
                }
            }
        }
        return new FourDMediaContent
        {
            Bytes = response.Body,
            ContentType = response.ContentType,
            FileName = fileName ?? Path.GetFileName(uri.LocalPath),
            RequestUri = response.RequestUri
        };
    }

    public async Task<FourDAuthResult> SignInAsync(FourDCredentials credentials,
        CancellationToken ct = default)
    {
        var result = await _sessionManager.SignInAsync(credentials, ct).ConfigureAwait(false);
        if (result.Session is not null) _contextAccessor.UpdateSession(result.Session);
        return result;
    }

    public async Task<FourDSession?> RestoreSessionAsync(CancellationToken ct = default)
    {
        var session = await _sessionManager.RestoreAsync(ct).ConfigureAwait(false);
        if (session is not null) _contextAccessor.UpdateSession(session);
        return session;
    }

    public async Task SignOutAsync(Func<CancellationToken, Task>? serverLogout = null,
        CancellationToken ct = default)
    {
        await _sessionManager.SignOutAsync(serverLogout, ct).ConfigureAwait(false);
        _contextAccessor.UpdateSession(null);
    }

    public async Task<JsonElement> InvokeDataStoreFunctionAsync(string functionName,
        IReadOnlyList<object?>? arguments = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(functionName);
        var root = await SendAsync(FourDRequest.Post(functionName,
            FourDJson.ToElement(arguments ?? Array.Empty<object?>())), ct).ConfigureAwait(false);
        return FourDFunctionResults.Unwrap(root);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await _sessionManager.DisposeAsync().ConfigureAwait(false);
        _ownedTransport?.Dispose();
    }
}
