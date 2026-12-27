using System.Text.Json;

namespace FourD.Core;

/// <summary>Authentication strategy configuration. Strategies are not interchangeable.</summary>
public sealed record FourDAuthentication
{
    public FourDAuthenticationKind Kind { get; init; } = FourDAuthenticationKind.Directory;

    /// <summary>Relative function path for <see cref="FourDAuthenticationKind.Authentify"/>.</summary>
    public string? FunctionPath { get; init; }

    /// <summary>Optional custom endpoint for bearer/OIDC exchange.</summary>
    public string? Endpoint { get; init; }

    /// <summary>Invoked with a custom provider's token payload to produce request headers.</summary>
    public Func<CancellationToken, Task<IReadOnlyDictionary<string, string>>>? CustomHeaders { get; init; }

    public JsonElement? CustomPayload { get; init; }

    public static FourDAuthentication Directory() => new() { Kind = FourDAuthenticationKind.Directory };

    public static FourDAuthentication Authentify(string functionPath = "$catalog/authentify") =>
        new() { Kind = FourDAuthenticationKind.Authentify, FunctionPath = functionPath };

    public static FourDAuthentication Guest() => new() { Kind = FourDAuthenticationKind.QMobileGuest };

    public static FourDAuthentication Email() => new() { Kind = FourDAuthenticationKind.QMobileEmail };

    public static FourDAuthentication Custom(string? endpoint = null,
        Func<CancellationToken, Task<IReadOnlyDictionary<string, string>>>? headers = null) =>
        new() { Kind = FourDAuthenticationKind.Custom, Endpoint = endpoint, CustomHeaders = headers };
}

public sealed record FourDSessionOptions
{
    public FourDSessionPersistence Persistence { get; init; } = FourDSessionPersistence.Memory;
    public string CookieName { get; init; } = "WASID4D";
    public TimeSpan LoginTimeout { get; init; } = TimeSpan.FromSeconds(30);
    /// <summary>Seconds before expiry at which the session is considered stale. Null means unknown.</summary>
    public TimeSpan? RefreshSkew { get; init; }
    public bool SingleFlightLogin { get; init; } = true;
    public bool RetryOnceOnUnauthorized { get; init; } = true;
    public string SecureStorageKeyPrefix { get; init; } = "fourd.session";
}

public sealed record FourDOfflineOptions
{
    public FourDOfflineMode Mode { get; init; } = FourDOfflineMode.OnlineOnly;
    public string? DatabasePath { get; init; }
    public bool Encrypt { get; init; }
    public bool RetainPartitionOnSignOut { get; init; }
    public int PageSize { get; init; } = 100;
    public bool EnableExperimentalDeltaSync { get; init; }
}

public sealed record FourDApplicationInfo(string? Name = null, string? Version = null, string? Build = null);

public sealed record FourDDeviceInfo(
    string? InstallationId = null,
    string? Platform = null,
    string? OsVersion = null,
    string? Model = null,
    string? Locale = null);
