namespace FourD.Maui;

public interface IFourDConnectivity
{
    bool IsConnected { get; }
    event EventHandler<bool>? ConnectivityChanged;
}

public interface IFourDAppLifecycle
{
    event EventHandler? Resumed;
    event EventHandler? Backgrounded;
}

public interface IFourDDeviceMetadataProvider
{
    Task<FourDDeviceInfo> GetAsync(CancellationToken ct = default);
    FourDApplicationInfo GetApplicationInfo();
}

/// <summary>Bridges platform connectivity and lifecycle signals to SDK sync requests.</summary>
public sealed class FourDSyncTrigger
{
    private readonly IFourDConnectivity _connectivity;
    private readonly IFourDAppLifecycle _lifecycle;

    public FourDSyncTrigger(IFourDConnectivity connectivity, IFourDAppLifecycle lifecycle)
    {
        _connectivity = connectivity;
        _lifecycle = lifecycle;
        _connectivity.ConnectivityChanged += (_, connected) =>
        {
            if (connected) SyncRequested?.Invoke(this, FourDSyncReason.ConnectivityRestored);
        };
        _lifecycle.Resumed += (_, _) => SyncRequested?.Invoke(this, FourDSyncReason.AppResumed);
    }

    public event EventHandler<FourDSyncReason>? SyncRequested;
}

public enum FourDSyncReason
{
    ConnectivityRestored,
    AppResumed,
    Explicit,
    ActionRequestedSync,
    PushRefresh
}

public sealed class FourDAuthenticatedMediaLoader
{
    private readonly IFourDClient _client;
    private readonly Dictionary<string, FourDMediaContent> _cache = new(StringComparer.Ordinal);

    public FourDAuthenticatedMediaLoader(IFourDClient client) => _client = client;

    public async Task<FourDMediaContent> LoadAsync(string url, bool useCache = true,
        CancellationToken ct = default)
    {
        if (useCache && _cache.TryGetValue(url, out var cached)) return cached;
        var content = await _client.DownloadAsync(url, ct).ConfigureAwait(false);
        if (useCache) _cache[url] = content;
        return content;
    }

    public void Clear() => _cache.Clear();
}
