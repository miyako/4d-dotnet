using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FourD.Core;

public sealed record FourDAttributeInfo(string Name, string? Type = null, bool Mandatory = false,
    bool Unique = false, JsonElement Raw = default);

public sealed record FourDRelationInfo(string Name, string? RelatedDataClass = null, string? RelationType = null,
    JsonElement Raw = default);

public sealed record FourDFunctionInfo(string Name, string? Scope = null, JsonElement Raw = default);

public sealed record FourDDataClassInfo
{
    public required string Name { get; init; }
    public IReadOnlyList<FourDAttributeInfo> Attributes { get; init; } = [];
    public IReadOnlyList<FourDRelationInfo> Relations { get; init; } = [];
    public IReadOnlyList<FourDFunctionInfo> Functions { get; init; } = [];
    public JsonElement Raw { get; init; }
}

public sealed record FourDCatalog
{
    public required string SchemaHash { get; init; }
    public DateTimeOffset FetchedAt { get; init; }
    public string? Version { get; init; }
    public IReadOnlyList<FourDDataClassInfo> DataClasses { get; init; } = [];
    public IReadOnlyList<FourDFunctionInfo> Functions { get; init; } = [];
    public JsonElement Raw { get; init; }

    public FourDDataClassInfo? FindDataClass(string name) =>
        DataClasses.FirstOrDefault(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}

public interface IFourDCatalog
{
    FourDCatalog? Current { get; }
    Task<FourDCatalog> GetAsync(CancellationToken ct = default);
    Task<JsonElement> GetAllAsync(CancellationToken ct = default);
    Task<FourDDataClassInfo> GetDataClassAsync(string name, CancellationToken ct = default);
    Task RefreshAsync(CancellationToken ct = default);
    event EventHandler<FourDSchemaChangedEventArgs>? SchemaChanged;
}

public sealed class FourDSchemaChangedEventArgs : EventArgs
{
    public required string OldHash { get; init; }
    public required string NewHash { get; init; }
    public IReadOnlyList<string> AddedDataClasses { get; init; } = [];
    public IReadOnlyList<string> RemovedDataClasses { get; init; } = [];
}

public sealed class FourDCatalogService : IFourDCatalog
{
    private readonly Func<FourDRequest, CancellationToken, Task<JsonElement>> _send;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private FourDCatalog? _current;
    private JsonElement _rawAll;

    public FourDCatalogService(Func<FourDRequest, CancellationToken, Task<JsonElement>> send) => _send = send;

    public FourDCatalog? Current => Volatile.Read(ref _current);
    public event EventHandler<FourDSchemaChangedEventArgs>? SchemaChanged;

    public async Task<FourDCatalog> GetAsync(CancellationToken ct = default)
    {
        var existing = Current;
        if (existing is not null) return existing;
        await RefreshAsync(ct).ConfigureAwait(false);
        return Current!;
    }

    public async Task<JsonElement> GetAllAsync(CancellationToken ct = default)
    {
        _rawAll = await _send(FourDRequest.Get("$catalog/$all"), ct).ConfigureAwait(false);
        return _rawAll;
    }

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var raw = await _send(FourDRequest.Get("$catalog/$all"), ct).ConfigureAwait(false);
            _rawAll = raw;
            var catalog = Parse(raw);
            var previous = _current;
            if (previous is not null && !string.Equals(previous.SchemaHash, catalog.SchemaHash, StringComparison.Ordinal))
            {
                var oldNames = previous.DataClasses.Select(d => d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var newNames = catalog.DataClasses.Select(d => d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                SchemaChanged?.Invoke(this, new FourDSchemaChangedEventArgs
                {
                    OldHash = previous.SchemaHash,
                    NewHash = catalog.SchemaHash,
                    AddedDataClasses = newNames.Except(oldNames, StringComparer.OrdinalIgnoreCase).ToArray(),
                    RemovedDataClasses = oldNames.Except(newNames, StringComparer.OrdinalIgnoreCase).ToArray()
                });
            }
            Volatile.Write(ref _current, catalog);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<FourDDataClassInfo> GetDataClassAsync(string name, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var raw = await _send(FourDRequest.Get($"$catalog/{Uri.EscapeDataString(name)}"), ct).ConfigureAwait(false);
        var info = ParseDataClass(raw, name);
        var existing = Current;
        if (existing is not null)
        {
            var list = existing.DataClasses.Where(d => !d.Name.Equals(info.Name, StringComparison.OrdinalIgnoreCase))
                .Append(info).ToArray();
            Volatile.Write(ref _current, existing with
            {
                DataClasses = list,
                SchemaHash = ComputeHash(FourDJson.ToElement(list.Select(d => d.Raw).ToArray()))
            });
        }
        return info;
    }

    public static FourDCatalog Parse(JsonElement raw)
    {
        var dataClasses = new List<FourDDataClassInfo>();
        var classes = FindArray(raw, "DataClasses", "dataClasses", "dataclasses", "dataClass");
        if (classes.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in classes.EnumerateArray())
                dataClasses.Add(ParseDataClass(item, FourDJson.GetString(item, "name") ?? FourDJson.GetString(item, "__name") ?? ""));
        }
        else if (classes.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in classes.EnumerateObject())
                dataClasses.Add(ParseDataClass(prop.Value, prop.Name));
        }

        var functions = ParseFunctions(raw, "Functions", "functions", "Methods");
        foreach (var dc in dataClasses)
            functions.AddRange(dc.Functions);

        var schemaSource = FourDJson.TryGetProperty(raw, "DataClasses", out var dcRaw) ? dcRaw : raw;
        return new FourDCatalog
        {
            SchemaHash = ComputeHash(schemaSource),
            FetchedAt = DateTimeOffset.UtcNow,
            Version = FourDJson.GetString(raw, "__version") ?? FourDJson.GetString(raw, "version"),
            DataClasses = dataClasses,
            Functions = functions,
            Raw = raw
        };
    }

    public static FourDDataClassInfo ParseDataClass(JsonElement raw, string fallbackName)
    {
        raw = FourDJson.UnwrapEntity(raw);
        var name = FourDJson.GetString(raw, "name") ?? FourDJson.GetString(raw, "__name") ?? fallbackName;
        var attributes = new List<FourDAttributeInfo>();
        var attrArray = FindArray(raw, "Attributes", "attributes");
        if (attrArray.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in attrArray.EnumerateArray())
            {
                var attrName = FourDJson.GetString(a, "name") ?? FourDJson.GetString(a, "__name");
                if (string.IsNullOrEmpty(attrName)) continue;
                attributes.Add(new FourDAttributeInfo(
                    attrName!,
                    FourDJson.GetString(a, "type") ?? FourDJson.GetString(a, "fieldType"),
                    IsTrue(a, "mandatory") || IsTrue(a, "required"),
                    IsTrue(a, "unique"),
                    a.Clone()));
            }
        }
        else if (attrArray.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in attrArray.EnumerateObject())
                attributes.Add(new FourDAttributeInfo(p.Name, FourDJson.GetString(p.Value, "type"), Raw: p.Value.Clone()));
        }

        var relations = new List<FourDRelationInfo>();
        var relArray = FindArray(raw, "Relations", "relations");
        if (relArray.ValueKind == JsonValueKind.Array)
        {
            foreach (var r in relArray.EnumerateArray())
            {
                var relName = FourDJson.GetString(r, "name") ?? FourDJson.GetString(r, "__name");
                if (string.IsNullOrEmpty(relName)) continue;
                relations.Add(new FourDRelationInfo(
                    relName!,
                    FourDJson.GetString(r, "relatedDataClass") ?? FourDJson.GetString(r, "relatedDataclass") ??
                    FourDJson.GetString(r, "dataClass"),
                    FourDJson.GetString(r, "relationType") ?? FourDJson.GetString(r, "type"),
                    r.Clone()));
            }
        }

        return new FourDDataClassInfo
        {
            Name = name,
            Attributes = attributes,
            Relations = relations,
            Functions = ParseFunctions(raw, "Functions", "functions", "Methods"),
            Raw = raw
        };
    }

    private static List<FourDFunctionInfo> ParseFunctions(JsonElement raw, params string[] names)
    {
        var result = new List<FourDFunctionInfo>();
        var array = FindArray(raw, names);
        if (array.ValueKind == JsonValueKind.Array)
        {
            foreach (var f in array.EnumerateArray())
            {
                var name = f.ValueKind == JsonValueKind.String
                    ? f.GetString()
                    : FourDJson.GetString(f, "name") ?? FourDJson.GetString(f, "__name");
                if (!string.IsNullOrEmpty(name))
                    result.Add(new FourDFunctionInfo(name!, FourDJson.GetString(f, "scope"), f.Clone()));
            }
        }
        return result;
    }

    private static JsonElement FindArray(JsonElement raw, params string[] names)
    {
        foreach (var name in names)
            if (FourDJson.TryGetProperty(raw, name, out var value) && value.ValueKind is JsonValueKind.Array or JsonValueKind.Object)
                return value;
        return default;
    }

    private static bool IsTrue(JsonElement element, string name)
    {
        if (!FourDJson.TryGetProperty(element, name, out var v)) return false;
        return v.ValueKind == JsonValueKind.True ||
               (v.ValueKind == JsonValueKind.String && bool.TryParse(v.GetString(), out var b) && b);
    }

    public static string ComputeHash(JsonElement element)
    {
        var text = element.GetRawText();
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
