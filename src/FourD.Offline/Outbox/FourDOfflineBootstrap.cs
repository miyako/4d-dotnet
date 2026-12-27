namespace FourD.Offline;

/// <summary>Convenience wiring: installation identity, partition creation and partition database opening.</summary>
public static class FourDOfflineBootstrap
{
    public static async Task<FourDOfflineManager> CreateAsync(IFourDClient client, FourDSyncOptions sync,
        string rootDirectory, string installationId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installationId);
        var partition = FourDPartition.FromContext(client.Context.Current, installationId,
            client.Profile.Application?.Name ?? "app");
        var manager = new FourDOfflineManager(client, sync, partition);
        await manager.OpenAsync(partition.ResolvePath(rootDirectory), ct).ConfigureAwait(false);
        return manager;
    }
}
