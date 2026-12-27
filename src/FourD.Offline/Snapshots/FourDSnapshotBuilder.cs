using System.Text.Json;

namespace FourD.Offline;

/// <summary>Produces a versioned SQLite snapshot with no secrets. Package the output as an app asset.</summary>
public sealed class FourDSnapshotBuilder
{
    public static async Task BuildAsync(IFourDClient client, FourDSyncOptions sync, string outputPath,
        string installationPlaceholder = "snapshot", CancellationToken ct = default)
    {
        var catalog = await client.Catalog.GetAsync(ct).ConfigureAwait(false);
        var temp = outputPath + ".tmp";
        if (File.Exists(temp)) File.Delete(temp);
        var partition = new FourDPartition(client.Profile.Name ?? "snapshot",
            client.Profile.Application?.Name ?? "app", "anonymous", installationPlaceholder);
        await using (var db = await FourDOfflineDatabase.OpenAsync(temp, partition, client.Profile.Offline, ct)
                         .ConfigureAwait(false))
        {
            var store = new FourDOfflineStore(db);
            foreach (var definition in sync.Definitions.Values)
            {
                var query = definition.ToQuery(client.Context.Current);
                var page = await client.DataClass(definition.Name).QueryAsync(query, ct).ConfigureAwait(false);
                foreach (var item in page.Items)
                {
                    var key = FourDJson.EntityKey(item) ??
                              throw new FourDProtocolException($"Entity of '{definition.Name}' has no __KEY.");
                    await store.PutEntityAsync(definition.Name, key, FourDJson.EntityStamp(item), item, ct: ct)
                        .ConfigureAwait(false);
                }
                await store.SaveSelectionAsync(new FourDSelectionState
                {
                    Id = $"{definition.Name}:{definition.ComputeHash()[..16]}",
                    SyncDefinitionHash = definition.ComputeHash(),
                    OrderedKeys = page.Items.Select(e => FourDJson.EntityKey(e) ?? "").ToArray(),
                    Count = page.Count ?? page.Items.Count,
                    RefreshedAt = DateTimeOffset.UtcNow
                }, ct).ConfigureAwait(false);
            }
            await db.SetMetadataAsync("catalogHash", catalog.SchemaHash, ct).ConfigureAwait(false);
            await db.SetMetadataAsync("generatedAt", DateTimeOffset.UtcNow.ToString("O"), ct).ConfigureAwait(false);
            await db.SetMetadataAsync("profile", client.Profile.Name ?? "", ct).ConfigureAwait(false);
            await db.SetMetadataAsync("schemaVersion", FourDOfflineDatabase.SchemaVersion.ToString(), ct).ConfigureAwait(false);
        }
        if (File.Exists(outputPath)) File.Delete(outputPath);
        File.Move(temp, outputPath);
    }
}

/// <summary>Copies and migrates an embedded snapshot into a user's partition at first launch.</summary>
public sealed class FourDSnapshotInstaller
{
    public static async Task InstallAsync(string snapshotPath, string partitionDatabasePath,
        CancellationToken ct = default)
    {
        if (!File.Exists(snapshotPath)) throw new FileNotFoundException("Snapshot not found.", snapshotPath);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(partitionDatabasePath))!);
        var temp = partitionDatabasePath + ".install";
        File.Copy(snapshotPath, temp, overwrite: true);
        File.Move(temp, partitionDatabasePath, overwrite: true);
        await Task.CompletedTask.ConfigureAwait(false);
    }
}
