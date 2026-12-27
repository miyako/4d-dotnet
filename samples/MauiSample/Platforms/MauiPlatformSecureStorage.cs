using FourD.Maui;

namespace FourDApp.Services;

/// <summary>MAUI SecureStorage implementation of the SDK's platform seam.</summary>
public sealed class MauiPlatformSecureStorage : IFourDPlatformSecureStorage
{
    public async Task<string?> GetAsync(string key, CancellationToken ct = default) =>
        await SecureStorage.Default.GetAsync(key).ConfigureAwait(false);

    public Task SetAsync(string key, string value, CancellationToken ct = default) =>
        SecureStorage.Default.SetAsync(key, value);

    public Task RemoveAsync(string key, CancellationToken ct = default)
    {
        SecureStorage.Default.Remove(key);
        return Task.CompletedTask;
    }
}
