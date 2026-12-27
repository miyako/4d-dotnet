using Microsoft.Data.Sqlite;

namespace FourD.Offline;

/// <summary>Opens one SQLite database for one partition and applies schema migrations.</summary>
public sealed class FourDOfflineDatabase : IAsyncDisposable
{
    public const int SchemaVersion = 1;
    private readonly SqliteConnection _connection;

    private FourDOfflineDatabase(SqliteConnection connection, FourDOfflineOptions options, FourDPartition partition)
    {
        _connection = connection;
        Options = options;
        Partition = partition;
    }

    public FourDOfflineOptions Options { get; }
    public FourDPartition Partition { get; }
    public SqliteConnection Connection => _connection;

    public static async Task<FourDOfflineDatabase> OpenAsync(string databasePath, FourDPartition partition,
        FourDOfflineOptions options, CancellationToken ct = default)
    {
        if (!string.IsNullOrEmpty(databasePath) && !databasePath.Equals(":memory:", StringComparison.Ordinal))
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        };
        if (options.Encrypt)
            throw new FourDOfflineException(
                "SQLite encryption requires a configured SQLCipher-capable provider; no key was supplied.");
        var connection = new SqliteConnection(builder.ToString());
        await connection.OpenAsync(ct).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(databasePath) && !databasePath.Equals(":memory:", StringComparison.Ordinal))
        {
            await using var pragma = connection.CreateCommand();
            pragma.CommandText = "PRAGMA journal_mode=WAL;";
            await pragma.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        await MigrateAsync(connection, ct).ConfigureAwait(false);
        return new FourDOfflineDatabase(connection, options, partition);
    }

    private static async Task MigrateAsync(SqliteConnection connection, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS Metadata (Key TEXT PRIMARY KEY, Value TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS Entities (
                DataClass TEXT NOT NULL, Key TEXT NOT NULL, Stamp TEXT, Json TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL, Tombstone INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (DataClass, Key));
            CREATE INDEX IF NOT EXISTS IX_Entities_Updated ON Entities(DataClass, UpdatedAt);
            CREATE TABLE IF NOT EXISTS Selections (
                Id TEXT PRIMARY KEY, SyncDefinitionHash TEXT NOT NULL, OrderedKeys TEXT NOT NULL,
                Count INTEGER NOT NULL, RefreshedAt TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS Outbox (
                OperationId TEXT PRIMARY KEY, Kind TEXT NOT NULL, DataClass TEXT, ActionName TEXT,
                ContextJson TEXT, Parameters TEXT NOT NULL, State TEXT NOT NULL, Attempts INTEGER NOT NULL DEFAULT 0,
                Error TEXT, CreatedAt TEXT NOT NULL, UpdatedAt TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS IX_Outbox_State ON Outbox(State, CreatedAt);
            CREATE TABLE IF NOT EXISTS Attachments (
                Id TEXT PRIMARY KEY, LocalPath TEXT, ServerUploadId TEXT, EntityDataClass TEXT, EntityKey TEXT,
                OutboxOperationId TEXT, MetadataJson TEXT);
            CREATE TABLE IF NOT EXISTS SyncState (
                Definition TEXT PRIMARY KEY, FilterHash TEXT, UserInfoHash TEXT, CatalogHash TEXT,
                LastSuccess TEXT, LastError TEXT, Cursor TEXT, Stamp TEXT);
            """;
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        await using var version = connection.CreateCommand();
        version.CommandText = "INSERT INTO Metadata(Key, Value) VALUES('schemaVersion', $v) " +
                              "ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value;";
        version.Parameters.AddWithValue("$v", SchemaVersion.ToString());
        await version.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<string?> GetMetadataAsync(string key, CancellationToken ct = default)
    {
        await using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT Value FROM Metadata WHERE Key=$key;";
        cmd.Parameters.AddWithValue("$key", key);
        return (await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false)) as string;
    }

    public async Task SetMetadataAsync(string key, string value, CancellationToken ct = default)
    {
        await using var cmd = _connection.CreateCommand();
        cmd.CommandText = "INSERT INTO Metadata(Key, Value) VALUES($key,$value) " +
                          "ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value;";
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$value", value);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync() => await _connection.DisposeAsync().ConfigureAwait(false);
}
