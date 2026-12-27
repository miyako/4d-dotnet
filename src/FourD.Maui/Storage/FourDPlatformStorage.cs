using System.Text.Json;

namespace FourD.Maui;

/// <summary>Minimal seam over MAUI SecureStorage so this package builds without a MAUI workload.</summary>
public interface IFourDPlatformSecureStorage
{
    Task<string?> GetAsync(string key, CancellationToken ct = default);
    Task SetAsync(string key, string value, CancellationToken ct = default);
    Task RemoveAsync(string key, CancellationToken ct = default);
}

/// <summary>Minimal seam over MAUI Preferences for non-secret values only.</summary>
public interface IFourDPreferences
{
    string? Get(string key, string? defaultValue = null);
    void Set(string key, string value);
    void Remove(string key);
}

/// <summary>Implements Core secure storage by delegating to the platform (SecureStorage on MAUI).</summary>
public sealed class PlatformFourDSecureStore : IFourDSecureStore
{
    private readonly IFourDPlatformSecureStorage _storage;
    public PlatformFourDSecureStore(IFourDPlatformSecureStorage storage) => _storage = storage;
    public Task<string?> GetAsync(string key, CancellationToken ct = default) => _storage.GetAsync(key, ct);
    public Task SetAsync(string key, string value, CancellationToken ct = default) => _storage.SetAsync(key, value, ct);
    public Task RemoveAsync(string key, CancellationToken ct = default) => _storage.RemoveAsync(key, ct);
}

/// <summary>Stable random installation identity stored in secure storage; never a hardware identifier.</summary>
public sealed class FourDInstallationIdentity
{
    private readonly IFourDSecureStore _store;
    private readonly string _key;
    private string? _cached;

    public FourDInstallationIdentity(IFourDSecureStore store, string key = "fourd.installation-id")
    {
        _store = store;
        _key = key;
    }

    public async Task<string> GetAsync(CancellationToken ct = default)
    {
        if (_cached is not null) return _cached;
        var existing = await _store.GetAsync(_key, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(existing))
        {
            existing = Guid.NewGuid().ToString("N");
            await _store.SetAsync(_key, existing, ct).ConfigureAwait(false);
        }
        _cached = existing;
        return existing;
    }
}

public sealed class InMemoryPlatformSecureStorage : IFourDPlatformSecureStorage
{
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);
    public Task<string?> GetAsync(string key, CancellationToken ct = default) =>
        Task.FromResult(_values.TryGetValue(key, out var v) ? v : null);
    public Task SetAsync(string key, string value, CancellationToken ct = default)
    {
        _values[key] = value;
        return Task.CompletedTask;
    }
    public Task RemoveAsync(string key, CancellationToken ct = default)
    {
        _values.Remove(key);
        return Task.CompletedTask;
    }
}

public sealed class InMemoryFourDPreferences : IFourDPreferences
{
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);
    public string? Get(string key, string? defaultValue = null) =>
        _values.TryGetValue(key, out var v) ? v : defaultValue;
    public void Set(string key, string value) => _values[key] = value;
    public void Remove(string key) => _values.Remove(key);
}
