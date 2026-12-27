using System.Text;
using System.Text.Json;

namespace FourD.Offline;

/// <summary>
/// Coordinates one offline partition: cache reads, filtered reconciliation, outbox enqueueing and
/// schema/userInfo invalidation. Each partition is a separate database file.
/// </summary>
public sealed class FourDOfflineManager : IAsyncDisposable
{
    private readonly IFourDClient _client;
    private readonly FourDSyncOptions _sync;
    private readonly FourDPartition _partition;
    private FourDOfflineDatabase? _database;
    private FourDOfflineStore? _store;

    public FourDOfflineManager(IFourDClient client, FourDSyncOptions sync, FourDPartition partition)
    {
        _client = client;
        _sync = sync;
        _partition = partition;
    }

    public FourDPartition Partition => _partition;
    public FourDOfflineStore Store => _store ?? throw new InvalidOperationException("Call OpenAsync first.");

    public async Task OpenAsync(string databasePath, CancellationToken ct = default)
    {
        _database = await FourDOfflineDatabase.OpenAsync(databasePath, _partition, _client.Profile.Offline, ct)
            .ConfigureAwait(false);
        _store = new FourDOfflineStore(_database);
    }

    public Task<FourDPage<JsonElement>> ReadCachedPageAsync(string dataClass, int skip = 0, int? top = null,
        CancellationToken ct = default)
    {
        return ReadInternalAsync(dataClass, skip, top, ct);

        async Task<FourDPage<JsonElement>> ReadInternalAsync(string dc, int s, int? t, CancellationToken token)
        {
            var items = await Store.GetEntitiesAsync(dc, s, t, ct: token).ConfigureAwait(false);
            return new FourDPage<JsonElement>
            {
                Items = items.Select(e => e.Json).ToArray(),
                Count = items.Count,
                First = s,
                IsTruncated = t is not null && items.Count >= t.Value,
                Raw = FourDJson.EmptyObject()
            };
        }
    }

    public async Task<JsonElement?> ReadCachedEntityAsync(string dataClass, string key, CancellationToken ct = default)
    {
        var cached = await Store.GetEntityAsync(dataClass, key, ct).ConfigureAwait(false);
        if (cached is null || cached.Tombstone) return null;
        return cached.Json;
    }

    /// <summary>Pulls one sync definition and applies it transactionally; the cursor is saved only after commit.</summary>
    public async Task<FourDPage<JsonElement>> PullAsync(string definitionName, CancellationToken ct = default)
    {
        var definition = _sync.Get(definitionName);
        var context = _client.Context.Current;
        var hash = definition.ComputeHash();
        var selectionId = $"{definition.Name}:{hash[..16]}";
        var existingState = await Store.GetSyncStateAsync(definition.Name, ct).ConfigureAwait(false);
        var userInfoHash = Hash(context.UserInfo?.ToJsonString() ?? "");
        if (existingState?.UserInfoHash is not null && existingState.UserInfoHash != userInfoHash)
            await Store.SaveSelectionAsync(new FourDSelectionState
            {
                Id = selectionId, SyncDefinitionHash = hash, RefreshedAt = DateTimeOffset.UtcNow
            }, ct).ConfigureAwait(false);

        var query = definition.ToQuery(context);
        var page = await _client.DataClass(definition.Name).QueryAsync(query, ct).ConfigureAwait(false);
        var previous = await Store.GetSelectionAsync(selectionId, ct).ConfigureAwait(false);

        var newKeys = page.Items.Select(e => FourDJson.EntityKey(e) ??
                                             throw new FourDProtocolException("Entity has no __KEY.")).ToArray();
        var newKeySet = newKeys.ToHashSet(StringComparer.Ordinal);

        await ExecuteSqlAsync("BEGIN IMMEDIATE;", ct).ConfigureAwait(false);
        try
        {
            // Entity writes use the same connection; the transaction makes the pull all-or-nothing.
            foreach (var item in page.Items)
            {
                var key = FourDJson.EntityKey(item)!;
                await Store.PutEntityAsync(definition.Name, key, FourDJson.EntityStamp(item), item, ct: ct)
                    .ConfigureAwait(false);
            }
            if (definition.ReconcileDeletions && previous is not null)
            {
                foreach (var removed in previous.OrderedKeys.Where(k => !newKeySet.Contains(k)))
                    await Store.DeleteEntityAsync(definition.Name, removed, ct).ConfigureAwait(false);
            }
            await Store.SaveSelectionAsync(new FourDSelectionState
            {
                Id = selectionId,
                SyncDefinitionHash = hash,
                OrderedKeys = newKeys,
                Count = page.Count ?? page.Items.Count,
                RefreshedAt = DateTimeOffset.UtcNow
            }, ct).ConfigureAwait(false);
            await Store.SaveSyncStateAsync(new FourDSyncState
            {
                Definition = definition.Name,
                FilterHash = Hash(definition.Filter ?? ""),
                UserInfoHash = userInfoHash,
                CatalogHash = _client.Catalog.Current?.SchemaHash,
                LastSuccess = DateTimeOffset.UtcNow,
                LastError = null,
                Cursor = page.Raw.GetRawText()
            }, ct).ConfigureAwait(false);
            await ExecuteSqlAsync("COMMIT;", ct).ConfigureAwait(false);
        }
        catch
        {
            try { await ExecuteSqlAsync("ROLLBACK;", ct).ConfigureAwait(false); } catch { /* Preserve original failure. */ }
            throw;
        }
        return page;
    }

    private async Task ExecuteSqlAsync(string sql, CancellationToken ct)
    {
        await using var cmd = _database!.Connection.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Queues a write durably. Operation IDs matter only if the server honors them.</summary>
    public async Task<string> EnqueueAsync(FourDOperationKind kind, string? dataClass, object? parameters,
        string? actionName = null, CancellationToken ct = default)
    {
        var contextJson = JsonSerializer.Serialize(_client.Context.Current with { Session = null }, FourDJson.Options);
        return await Store.EnqueueAsync(kind, dataClass, actionName, contextJson,
            parameters is JsonElement element ? element : FourDJson.ToElement(parameters ?? new { }), ct)
            .ConfigureAwait(false);
    }

    public Task<FourDPage<JsonElement>> ReadAsync(string dataClass, FourDQuery? query = null,
        CancellationToken ct = default) => ReadCachedPageAsync(dataClass, query?.Skip ?? 0, query?.Top, ct);

    private static string Hash(string text) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    public ValueTask DisposeAsync() => _database?.DisposeAsync() ?? ValueTask.CompletedTask;
}
