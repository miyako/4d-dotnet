using System.Text.Json;

namespace FourD.Offline;

/// <summary>SQLite-backed cache and durable outbox for a single partition.</summary>
public sealed class FourDOfflineStore
{
    private readonly FourDOfflineDatabase _db;
    public FourDOfflineStore(FourDOfflineDatabase db) => _db = db;
    public FourDPartition Partition => _db.Partition;

    // ---------- Entity cache ----------
    public async Task PutEntityAsync(string dataClass, string key, string? stamp, JsonElement json,
        bool tombstone = false, CancellationToken ct = default)
    {
        await using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Entities(DataClass, Key, Stamp, Json, UpdatedAt, Tombstone)
            VALUES($dc,$key,$stamp,$json,$updated,$tomb)
            ON CONFLICT(DataClass, Key) DO UPDATE SET
                Stamp=excluded.Stamp, Json=excluded.Json, UpdatedAt=excluded.UpdatedAt, Tombstone=excluded.Tombstone;
            """;
        cmd.Parameters.AddWithValue("$dc", dataClass);
        cmd.Parameters.AddWithValue("$key", key ?? "");
        cmd.Parameters.AddWithValue("$stamp", (object?)stamp ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$json", json.GetRawText());
        cmd.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$tomb", tombstone ? 1 : 0);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<FourDCachedEntity?> GetEntityAsync(string dataClass, string key, CancellationToken ct = default)
    {
        await using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = "SELECT Stamp, Json, UpdatedAt, Tombstone FROM Entities WHERE DataClass=$dc AND Key=$key;";
        cmd.Parameters.AddWithValue("$dc", dataClass);
        cmd.Parameters.AddWithValue("$key", key);
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (!await reader.ReadAsync(ct).ConfigureAwait(false)) return null;
        return ReadEntity(dataClass, key, reader);
    }

    public async Task<IReadOnlyList<FourDCachedEntity>> GetEntitiesAsync(string dataClass, int skip = 0,
        int? top = null, bool includeTombstones = false, CancellationToken ct = default)
    {
        await using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = "SELECT Key, Stamp, Json, UpdatedAt, Tombstone FROM Entities WHERE DataClass=$dc " +
                          (includeTombstones ? "" : "AND Tombstone=0 ") +
                          "ORDER BY Key LIMIT $top OFFSET $skip;";
        cmd.Parameters.AddWithValue("$dc", dataClass);
        cmd.Parameters.AddWithValue("$top", top ?? -1);
        cmd.Parameters.AddWithValue("$skip", skip);
        var result = new List<FourDCachedEntity>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var key = reader.GetString(0);
            var stamp = reader.IsDBNull(1) ? null : reader.GetString(1);
            var json = ParseJson(reader.GetString(2));
            var updated = DateTimeOffset.Parse(reader.GetString(3), null, System.Globalization.DateTimeStyles.RoundtripKind);
            result.Add(new FourDCachedEntity
            {
                DataClass = dataClass, Key = key, Stamp = stamp, Json = json,
                UpdatedAt = updated, Tombstone = reader.GetInt32(4) != 0
            });
        }
        return result;
    }

    public async Task DeleteEntityAsync(string dataClass, string key, CancellationToken ct = default) =>
        await PutEntityAsync(dataClass, key, null, FourDJson.EmptyObject(), tombstone: true, ct).ConfigureAwait(false);

    private static FourDCachedEntity ReadEntity(string dataClass, string key,
        Microsoft.Data.Sqlite.SqliteDataReader reader)
    {
        var stamp = reader.IsDBNull(0) ? null : reader.GetString(0);
        var json = ParseJson(reader.GetString(1));
        var updated = DateTimeOffset.Parse(reader.GetString(2), null, System.Globalization.DateTimeStyles.RoundtripKind);
        var tomb = reader.GetInt32(3) != 0;
        return new FourDCachedEntity
        {
            DataClass = dataClass, Key = key, Stamp = stamp, Json = json, UpdatedAt = updated, Tombstone = tomb
        };
    }

    private static JsonElement ParseJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    // ---------- Selections ----------
    public async Task SaveSelectionAsync(FourDSelectionState state, CancellationToken ct = default)
    {
        await using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Selections(Id, SyncDefinitionHash, OrderedKeys, Count, RefreshedAt)
            VALUES($id,$hash,$keys,$count,$at)
            ON CONFLICT(Id) DO UPDATE SET SyncDefinitionHash=excluded.SyncDefinitionHash,
                OrderedKeys=excluded.OrderedKeys, Count=excluded.Count, RefreshedAt=excluded.RefreshedAt;
            """;
        cmd.Parameters.AddWithValue("$id", state.Id);
        cmd.Parameters.AddWithValue("$hash", state.SyncDefinitionHash);
        cmd.Parameters.AddWithValue("$keys", JsonSerializer.Serialize(state.OrderedKeys, FourDJson.Options));
        cmd.Parameters.AddWithValue("$count", state.Count);
        cmd.Parameters.AddWithValue("$at", state.RefreshedAt.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<FourDSelectionState?> GetSelectionAsync(string id, CancellationToken ct = default)
    {
        await using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = "SELECT SyncDefinitionHash, OrderedKeys, Count, RefreshedAt FROM Selections WHERE Id=$id;";
        cmd.Parameters.AddWithValue("$id", id);
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (!await reader.ReadAsync(ct).ConfigureAwait(false)) return null;
        var keys = JsonSerializer.Deserialize<string[]>(reader.GetString(1), FourDJson.Options) ?? [];
        return new FourDSelectionState
        {
            Id = id, SyncDefinitionHash = reader.GetString(0), OrderedKeys = keys,
            Count = reader.GetInt64(2),
            RefreshedAt = DateTimeOffset.Parse(reader.GetString(3), null, System.Globalization.DateTimeStyles.RoundtripKind)
        };
    }

    // ---------- Sync state ----------
    public async Task SaveSyncStateAsync(FourDSyncState state, CancellationToken ct = default)
    {
        await using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO SyncState(Definition, FilterHash, UserInfoHash, CatalogHash, LastSuccess, LastError, Cursor)
            VALUES($d,$f,$u,$c,$s,$e,$cur)
            ON CONFLICT(Definition) DO UPDATE SET FilterHash=excluded.FilterHash,
                UserInfoHash=excluded.UserInfoHash, CatalogHash=excluded.CatalogHash,
                LastSuccess=excluded.LastSuccess, LastError=excluded.LastError, Cursor=excluded.Cursor;
            """;
        cmd.Parameters.AddWithValue("$d", state.Definition);
        cmd.Parameters.AddWithValue("$f", (object?)state.FilterHash ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$u", (object?)state.UserInfoHash ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$c", (object?)state.CatalogHash ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$s", (object?)state.LastSuccess?.ToString("O") ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$e", (object?)state.LastError ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$cur", (object?)state.Cursor ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<FourDSyncState?> GetSyncStateAsync(string definition, CancellationToken ct = default)
    {
        await using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = "SELECT FilterHash, UserInfoHash, CatalogHash, LastSuccess, LastError, Cursor " +
                          "FROM SyncState WHERE Definition=$d;";
        cmd.Parameters.AddWithValue("$d", definition);
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (!await reader.ReadAsync(ct).ConfigureAwait(false)) return null;
        return new FourDSyncState
        {
            Definition = definition,
            FilterHash = reader.IsDBNull(0) ? null : reader.GetString(0),
            UserInfoHash = reader.IsDBNull(1) ? null : reader.GetString(1),
            CatalogHash = reader.IsDBNull(2) ? null : reader.GetString(2),
            LastSuccess = reader.IsDBNull(3) ? null :
                DateTimeOffset.Parse(reader.GetString(3), null, System.Globalization.DateTimeStyles.RoundtripKind),
            LastError = reader.IsDBNull(4) ? null : reader.GetString(4),
            Cursor = reader.IsDBNull(5) ? null : reader.GetString(5)
        };
    }

    // ---------- Outbox ----------
    public async Task<string> EnqueueAsync(FourDOperationKind kind, string? dataClass, string? actionName,
        string? contextJson, JsonElement parameters, CancellationToken ct = default)
    {
        var id = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow.ToString("O");
        await using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Outbox(OperationId, Kind, DataClass, ActionName, ContextJson, Parameters, State,
                Attempts, Error, CreatedAt, UpdatedAt)
            VALUES($id,$kind,$dc,$action,$ctx,$params,'Pending',0,NULL,$created,$updated);
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$kind", kind.ToString());
        cmd.Parameters.AddWithValue("$dc", (object?)dataClass ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$action", (object?)actionName ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$ctx", (object?)contextJson ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$params", parameters.GetRawText());
        cmd.Parameters.AddWithValue("$created", now);
        cmd.Parameters.AddWithValue("$updated", now);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        return id;
    }

    public async Task<FourDOperation?> GetOperationAsync(string id, CancellationToken ct = default)
    {
        await using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = "SELECT OperationId, Kind, DataClass, ActionName, ContextJson, Parameters, State, " +
                          "Attempts, Error, CreatedAt, UpdatedAt FROM Outbox WHERE OperationId=$id;";
        cmd.Parameters.AddWithValue("$id", id);
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (!await reader.ReadAsync(ct).ConfigureAwait(false)) return null;
        return ReadOperation(reader);
    }

    public async Task<IReadOnlyList<FourDOperation>> GetOperationsAsync(FourDOutboxState? state = null,
        int limit = 100, CancellationToken ct = default)
    {
        await using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = "SELECT OperationId, Kind, DataClass, ActionName, ContextJson, Parameters, State, " +
                          "Attempts, Error, CreatedAt, UpdatedAt FROM Outbox " +
                          (state is null ? "" : "WHERE State=$state ") +
                          "ORDER BY CreatedAt LIMIT $limit;";
        if (state is not null) cmd.Parameters.AddWithValue("$state", state.Value.ToString());
        cmd.Parameters.AddWithValue("$limit", limit);
        var result = new List<FourDOperation>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false)) result.Add(ReadOperation(reader));
        return result;
    }

    private static FourDOperation ReadOperation(Microsoft.Data.Sqlite.SqliteDataReader r) => new()
    {
        OperationId = r.GetString(0),
        Kind = Enum.Parse<FourDOperationKind>(r.GetString(1)),
        DataClass = r.IsDBNull(2) ? null : r.GetString(2),
        ActionName = r.IsDBNull(3) ? null : r.GetString(3),
        ContextJson = r.IsDBNull(4) ? null : r.GetString(4),
        Parameters = ParseJson(r.GetString(5)),
        State = Enum.Parse<FourDOutboxState>(r.GetString(6)),
        Attempts = r.GetInt32(7),
        Error = r.IsDBNull(8) ? null : r.GetString(8),
        CreatedAt = DateTimeOffset.Parse(r.GetString(9), null, System.Globalization.DateTimeStyles.RoundtripKind),
        UpdatedAt = DateTimeOffset.Parse(r.GetString(10), null, System.Globalization.DateTimeStyles.RoundtripKind)
    };

    /// <summary>Atomically claims a pending operation for sending. Safe across concurrent workers.</summary>
    public async Task<bool> TryBeginSendAsync(string id, CancellationToken ct = default)
    {
        await using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = "UPDATE Outbox SET State='Sending', Attempts=Attempts+1, UpdatedAt=$now " +
                          "WHERE OperationId=$id AND State='Pending';";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        return await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false) == 1;
    }

    public async Task TransitionAsync(string id, FourDOutboxState to, string? error = null,
        CancellationToken ct = default)
    {
        var op = await GetOperationAsync(id, ct).ConfigureAwait(false)
                 ?? throw new FourDOfflineException($"Outbox operation '{id}' was not found.");
        FourDOutboxTransitions.EnsureTransition(op.State, to);
        await using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = "UPDATE Outbox SET State=$state, Error=$error, UpdatedAt=$now WHERE OperationId=$id;";
        cmd.Parameters.AddWithValue("$state", to.ToString());
        cmd.Parameters.AddWithValue("$error", (object?)error ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task EditRejectedAsync(string id, JsonElement newParameters, CancellationToken ct = default)
    {
        var op = await GetOperationAsync(id, ct).ConfigureAwait(false)
                 ?? throw new FourDOfflineException($"Outbox operation '{id}' was not found.");
        if (op.State != FourDOutboxState.Rejected)
            throw new FourDOfflineException("Only rejected operations can be edited.");
        FourDOutboxTransitions.EnsureTransition(op.State, FourDOutboxState.Edited);
        await using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = "UPDATE Outbox SET State='Edited', Parameters=$p, UpdatedAt=$now WHERE OperationId=$id;";
        cmd.Parameters.AddWithValue("$p", newParameters.GetRawText());
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task EditConflictAsync(string id, JsonElement resolvedParameters, CancellationToken ct = default)
    {
        var op = await GetOperationAsync(id, ct).ConfigureAwait(false)
                 ?? throw new FourDOfflineException($"Outbox operation '{id}' was not found.");
        if (op.State != FourDOutboxState.Conflict)
            throw new FourDOfflineException("Only conflicting operations can be resolved.");
        await using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = "UPDATE Outbox SET Parameters=$p, UpdatedAt=$now WHERE OperationId=$id;";
        cmd.Parameters.AddWithValue("$p", resolvedParameters.GetRawText());
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task ResubmitAsync(string id, CancellationToken ct = default)
    {
        var op = await GetOperationAsync(id, ct).ConfigureAwait(false)
                 ?? throw new FourDOfflineException($"Outbox operation '{id}' was not found.");
        if (op.State is not (FourDOutboxState.Edited or FourDOutboxState.Resolved or FourDOutboxState.RetryScheduled or FourDOutboxState.DeadLetter))
            throw new FourDOfflineException($"Operation in state {op.State} cannot be resubmitted.");
        FourDOutboxTransitions.EnsureTransition(op.State, FourDOutboxState.Pending);
        await TransitionRawAsync(id, FourDOutboxState.Pending, null, ct).ConfigureAwait(false);
    }

    private async Task TransitionRawAsync(string id, FourDOutboxState to, string? error, CancellationToken ct)
    {
        await using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = "UPDATE Outbox SET State=$state, Error=$error, UpdatedAt=$now WHERE OperationId=$id;";
        cmd.Parameters.AddWithValue("$state", to.ToString());
        cmd.Parameters.AddWithValue("$error", (object?)error ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task AddAttachmentAsync(string id, string? localPath, string? serverUploadId,
        string? entityDataClass, string? entityKey, string? outboxOperationId, CancellationToken ct = default)
    {
        await using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = "INSERT INTO Attachments(Id, LocalPath, ServerUploadId, EntityDataClass, EntityKey, " +
                          "OutboxOperationId, MetadataJson) VALUES($id,$path,$upload,$dc,$key,$op,NULL);";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$path", (object?)localPath ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$upload", (object?)serverUploadId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$dc", (object?)entityDataClass ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$key", (object?)entityKey ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$op", (object?)outboxOperationId ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<(string Id, string? LocalPath, string? ServerUploadId)>>
        GetAttachmentsForOperationAsync(string operationId, CancellationToken ct = default)
    {
        await using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = "SELECT Id, LocalPath, ServerUploadId FROM Attachments WHERE OutboxOperationId=$op;";
        cmd.Parameters.AddWithValue("$op", operationId);
        var result = new List<(string, string?, string?)>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
            result.Add((reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2)));
        return result;
    }
}
