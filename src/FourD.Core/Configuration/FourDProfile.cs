using System.Text.Json;

namespace FourD.Core;

/// <summary>Most parameters of a single URI query. Only parameters supported by the server profile are emitted.</summary>
public sealed record FourDQuery
{
    public string? Filter { get; init; }
    public IReadOnlyList<object?> Parameters { get; init; } = [];
    public string? OrderBy { get; init; }
    public int? Skip { get; init; }
    public int? Top { get; init; }
    public int? Limit { get; init; }
    public IReadOnlyList<string> Attributes { get; init; } = [];
    public IReadOnlyList<string> Expand { get; init; } = [];
    public bool? Distinct { get; init; }
    public string? Compute { get; init; }
    public bool? AsArray { get; init; }
    public bool? QueryPlan { get; init; }
    public bool? QueryPath { get; init; }
    /// <summary>Escape hatch for additional server-supported query parameters.</summary>
    public IReadOnlyDictionary<string, string> RawOptions { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public FourDQuery With(Action<Builder> configure)
    {
        var b = new Builder(this);
        configure(b);
        return b.Build();
    }

    public sealed class Builder
    {
        private FourDQuery _current;
        private readonly List<(string Key, string Value)> _raw = [];

        internal Builder(FourDQuery source) => _current = source;

        public Builder Filter(string? value) { _current = _current with { Filter = value }; return this; }
        public Builder Parameters(params object?[] values) { _current = _current with { Parameters = values }; return this; }
        public Builder OrderBy(string? value) { _current = _current with { OrderBy = value }; return this; }
        public Builder Skip(int? value) { _current = _current with { Skip = value }; return this; }
        public Builder Top(int? value) { _current = _current with { Top = value }; return this; }
        public Builder Limit(int? value) { _current = _current with { Limit = value }; return this; }
        public Builder Attributes(params string[] values) { _current = _current with { Attributes = values }; return this; }
        public Builder Expand(params string[] values) { _current = _current with { Expand = values }; return this; }
        public Builder Distinct(bool? value) { _current = _current with { Distinct = value }; return this; }
        public Builder Compute(string? value) { _current = _current with { Compute = value }; return this; }
        public Builder AsArray(bool? value) { _current = _current with { AsArray = value }; return this; }
        public Builder QueryPlan(bool? value) { _current = _current with { QueryPlan = value }; return this; }
        public Builder QueryPath(bool? value) { _current = _current with { QueryPath = value }; return this; }
        public Builder Raw(string key, string value) { _raw.Add((key, value)); return this; }

        public FourDQuery Build()
        {
            var raw = new Dictionary<string, string>(_current.RawOptions, StringComparer.OrdinalIgnoreCase);
            foreach (var (k, v) in _raw) raw[k] = v;
            return _current with { RawOptions = raw };
        }
    }
}

public sealed record FourDProfile
{
    public required Uri ServerUri { get; init; }
    public FourDProtocol Protocol { get; init; } = FourDProtocol.Rest;
    public FourDAuthentication Authentication { get; init; } = FourDAuthentication.Directory();
    public FourDSessionOptions Session { get; init; } = new();
    public FourDOfflineOptions Offline { get; init; } = new();
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(100);
    public TimeSpan? OperationTimeout { get; init; }
    public int MaxRetries { get; init; } = 2;
    public TimeSpan InitialRetryDelay { get; init; } = TimeSpan.FromMilliseconds(200);
    public IReadOnlyDictionary<string, string> Headers { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public FourDApplicationInfo? Application { get; init; }
    public FourDDeviceInfo? Device { get; init; }
    /// <summary>Explicit opt-in for plain HTTP; only for development profiles.</summary>
    public bool AllowInsecureHttp { get; init; }
    public bool AllowCrossOriginMedia { get; init; }
    public IReadOnlyList<string> CertificatePublicKeyPins { get; init; } = [];
    public JsonSerializerOptions? SerializerOptions { get; init; }
    public string? Name { get; init; }

    public Uri BaseUri
    {
        get
        {
            var text = ServerUri.AbsoluteUri;
            if (!text.EndsWith('/')) text += "/";
            if (!text.EndsWith("/rest/", StringComparison.OrdinalIgnoreCase) &&
                !text.EndsWith("/rest", StringComparison.OrdinalIgnoreCase))
            {
                text += "rest/";
            }
            return new Uri(text, UriKind.Absolute);
        }
    }

    public void Validate()
    {
        if (!ServerUri.IsAbsoluteUri)
            throw new ArgumentException("ServerUri must be an absolute URI.", nameof(ServerUri));
        if (ServerUri.Scheme != Uri.UriSchemeHttps && !AllowInsecureHttp)
            throw new InvalidOperationException(
                "HTTPS is required. Set AllowInsecureHttp only on an explicit development profile.");
        if (ServerUri.Scheme is not ("http" or "https"))
            throw new InvalidOperationException("ServerUri must use http or https.");
        if (Protocol == FourDProtocol.QMobile &&
            Authentication.Kind is FourDAuthenticationKind.QMobileGuest or FourDAuthenticationKind.QMobileEmail)
        {
            // QMobile contracts are gated separately by the QMobile capability registry.
        }
        if (Protocol == FourDProtocol.Rest &&
            Authentication.Kind is FourDAuthenticationKind.QMobileGuest or FourDAuthenticationKind.QMobileEmail)
        {
            throw new InvalidOperationException(
                "QMobile authentication cannot be used with the REST protocol profile.");
        }
        if (Headers.Keys.Any(k => k.Equals("Authorization", StringComparison.OrdinalIgnoreCase) ||
                                  k.Equals("4D-PASSWORD", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(
                "Profile-scoped headers must not contain credentials; configure an authentication strategy.");
        if (RequestTimeout <= TimeSpan.Zero)
            throw new InvalidOperationException("RequestTimeout must be positive.");
    }
}

public sealed class FourDProfileBuilder
{
    private FourDProfile _profile = new() { ServerUri = new Uri("https://localhost/rest/") };
    public FourDProfileBuilder ServerUri(Uri uri) { _profile = _profile with { ServerUri = uri }; return this; }
    public FourDProfileBuilder Protocol(FourDProtocol protocol) { _profile = _profile with { Protocol = protocol }; return this; }
    public FourDProfileBuilder Authentication(FourDAuthentication auth) { _profile = _profile with { Authentication = auth }; return this; }
    public FourDProfileBuilder Session(Action<FourDSessionOptionsBuilder> configure)
    {
        var b = new FourDSessionOptionsBuilder(_profile.Session);
        configure(b);
        _profile = _profile with { Session = b.Build() };
        return this;
    }
    public FourDProfileBuilder Offline(FourDOfflineOptions options) { _profile = _profile with { Offline = options }; return this; }
    public FourDProfileBuilder AllowInsecureHttp(bool allow = true) { _profile = _profile with { AllowInsecureHttp = allow }; return this; }
    public FourDProfileBuilder Header(string name, string value)
    {
        var h = new Dictionary<string, string>(_profile.Headers, StringComparer.OrdinalIgnoreCase) { [name] = value };
        _profile = _profile with { Headers = h };
        return this;
    }
    public FourDProfile Build() { _profile.Validate(); return _profile; }
}

public sealed class FourDSessionOptionsBuilder
{
    private FourDSessionOptions _options;
    internal FourDSessionOptionsBuilder(FourDSessionOptions options) => _options = options;
    public FourDSessionOptionsBuilder Persistence(FourDSessionPersistence persistence) { _options = _options with { Persistence = persistence }; return this; }
    public FourDSessionOptionsBuilder CookieName(string name) { _options = _options with { CookieName = name }; return this; }
    public FourDSessionOptionsBuilder RetryOnceOnUnauthorized(bool value) { _options = _options with { RetryOnceOnUnauthorized = value }; return this; }
    internal FourDSessionOptions Build() => _options;
}

public sealed class FourDOptions
{
    private readonly Dictionary<string, FourDProfile> _profiles = new(StringComparer.Ordinal);
    public string? DefaultProfile { get; set; }
    public IReadOnlyDictionary<string, FourDProfile> Profiles => _profiles;

    public FourDOptions AddProfile(string name, Action<FourDProfileBuilder> configure)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var builder = new FourDProfileBuilder();
        configure(builder);
        var profile = builder.Build() with { Name = name };
        _profiles[name] = profile;
        return this;
    }

    public FourDProfile GetProfile(string? name = null)
    {
        name ??= DefaultProfile ?? throw new InvalidOperationException("No default FourD profile is configured.");
        if (!_profiles.TryGetValue(name, out var profile))
            throw new KeyNotFoundException($"FourD profile '{name}' is not configured.");
        return profile;
    }
}
