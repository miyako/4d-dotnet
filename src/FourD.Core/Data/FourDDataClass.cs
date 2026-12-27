using System.Globalization;
using System.Text.Json;

namespace FourD.Core;

public sealed record FourDPage<T>
{
    public IReadOnlyList<T> Items { get; init; } = [];
    public long? Count { get; init; }
    public long? First { get; init; }
    public bool IsTruncated { get; init; }
    public FourDEntitySetHandle? EntitySet { get; init; }
    public JsonElement Raw { get; init; }
}

public sealed record FourDEntitySetHandle(string Uri, string? Id = null, DateTimeOffset? ExpiresAt = null,
    JsonElement? Raw = null);

public interface IFourDEntitySet<T> : IAsyncDisposable
{
    FourDEntitySetHandle Handle { get; }
    Task<FourDPage<T>> GetPageAsync(int skip, int top, CancellationToken ct = default);
    IAsyncEnumerable<T> EnumerateAsync(CancellationToken ct = default);
    Task ReleaseAsync(CancellationToken ct = default);
}

public interface IFourDEntity
{
    string? Key { get; set; }
    string? Stamp { get; set; }
}

public interface IFourDDataClass
{
    string Name { get; }
    Task<FourDPage<JsonElement>> QueryAsync(FourDQuery? query = null, CancellationToken ct = default);
    Task<JsonElement> GetEntityAsync(object key, IReadOnlyList<string>? expand = null, CancellationToken ct = default);
    Task<JsonElement> CreateAsync(object entity, CancellationToken ct = default);
    Task<JsonElement> UpdateAsync(object key, object patch, string? stamp = null, CancellationToken ct = default);
    Task DeleteAsync(object key, string? stamp = null, CancellationToken ct = default);
    Task<JsonElement> LockAsync(object key, CancellationToken ct = default);
    Task<JsonElement> UnlockAsync(object key, CancellationToken ct = default);
    Task<JsonElement> InvokeFunctionAsync(string functionName, IReadOnlyList<object?>? arguments = null,
        CancellationToken ct = default);
    Task<JsonElement> InvokeEntityFunctionAsync(object key, string functionName,
        IReadOnlyList<object?>? arguments = null, CancellationToken ct = default);
    FourDQueryBuilder Query();
    FourDTypedQuery<T> Query<T>() where T : class;
    FourDEntitySet<T> CreateEntitySet<T>(FourDQuery? query = null) where T : class;
}

/// <summary>
/// Dynamic ORDA dataclass access. Most path/method/envelope assumptions are provisional and
/// require verification against captured 4D Server responses.
/// </summary>
public sealed class FourDDataClass : IFourDDataClass
{
    private readonly IFourDClient _client;
    public FourDDataClass(IFourDClient client, string name)
    {
        _client = client;
        Name = name;
    }

    public string Name { get; }

    public FourDQueryBuilder Query() => new(_client, Name);

    public FourDTypedQuery<T> Query<T>() where T : class =>
        new(_client, Name, json => json.Deserialize<T>(_client.Profile.SerializerOptions ?? FourDJson.Options)
                                    ?? throw new FourDProtocolException($"Could not deserialize {typeof(T).Name}."));

    public FourDEntitySet<T> CreateEntitySet<T>(FourDQuery? query = null) where T : class =>
        new(_client, Name, query ?? new FourDQuery(),
            json => json.Deserialize<T>(_client.Profile.SerializerOptions ?? FourDJson.Options)
                    ?? throw new FourDProtocolException($"Could not deserialize {typeof(T).Name}."));

    public async Task<FourDPage<JsonElement>> QueryAsync(FourDQuery? query = null, CancellationToken ct = default)
    {
        query ??= new FourDQuery();
        var options = FourDUri.QueryOptions(query);
        var request = FourDRequest.Get(EscapeSegment(Name)) with { Query = options };
        var root = await _client.SendAsync(request, ct).ConfigureAwait(false);
        var items = FourDJson.ExtractEntities(root);
        var count = FourDJson.GetInt64(root, FourDMetadata.Count);
        var first = FourDJson.GetInt64(root, FourDMetadata.First);
        var entitySet = TryParseEntitySet(root);
        var top = query.Limit ?? query.Top;
        return new FourDPage<JsonElement>
        {
            Items = items,
            Count = count ?? items.Count,
            First = first,
            IsTruncated = top is not null && items.Count >= top.Value,
            EntitySet = entitySet,
            Raw = root
        };
    }

    public async Task<JsonElement> GetEntityAsync(object key, IReadOnlyList<string>? expand = null,
        CancellationToken ct = default)
    {
        var query = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (expand is { Count: > 0 }) query["$expand"] = string.Join(",", expand);
        var root = await _client.SendAsync(
            FourDRequest.Get(EntityPath(Name, key)) with { Query = query }, ct)
            .ConfigureAwait(false);
        return FourDJson.UnwrapEntity(root);
    }

    public async Task<JsonElement> CreateAsync(object entity, CancellationToken ct = default)
    {
        var root = await _client.SendAsync(
            FourDRequest.Post(EscapeSegment(Name), NormalizeWriteBody(entity, null)), ct).ConfigureAwait(false);
        return FourDJson.UnwrapEntity(root);
    }

    public async Task<JsonElement> UpdateAsync(object key, object patch, string? stamp = null,
        CancellationToken ct = default)
    {
        // 4D 21.2 requires PUT (PATCH returns the entity unchanged) and reads __KEY/__STAMP from
        // the JSON body. Without __KEY a PUT creates a new entity.
        var body = NormalizeWriteBody(patch, stamp, key);
        var root = await _client.SendAsync(
            FourDRequest.Put(EntityPath(Name, key), body), ct).ConfigureAwait(false);
        return FourDJson.UnwrapEntity(root);
    }

    public async Task DeleteAsync(object key, string? stamp = null, CancellationToken ct = default)
    {
        var request = FourDRequest.Delete(EntityPath(Name, key));
        if (!string.IsNullOrEmpty(stamp))
        {
            request = request with
            {
                JsonBody = FourDJson.ToElement(new Dictionary<string, object?> { [FourDMetadata.Stamp] = stamp }),
                Query = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { [FourDMetadata.Stamp] = stamp }
            };
        }
        await _client.SendAsync(request, ct).ConfigureAwait(false);
    }

    public async Task<JsonElement> LockAsync(object key, CancellationToken ct = default)
    {
        var root = await _client.SendAsync(FourDRequest.Post(
            $"{EscapeSegment(Name)}/{EscapeKey(key)}/$lock"), ct).ConfigureAwait(false);
        return root;
    }

    public async Task<JsonElement> UnlockAsync(object key, CancellationToken ct = default)
    {
        var root = await _client.SendAsync(FourDRequest.Post(
            $"{EscapeSegment(Name)}/{EscapeKey(key)}/$unlock"), ct).ConfigureAwait(false);
        return root;
    }

    public async Task<JsonElement> InvokeFunctionAsync(string functionName,
        IReadOnlyList<object?>? arguments = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(functionName);
        var body = FourDJson.ToElement(arguments ?? Array.Empty<object?>());
        var root = await _client.SendAsync(FourDRequest.Post(
            $"{EscapeSegment(Name)}/{EscapeSegment(functionName)}", body), ct).ConfigureAwait(false);
        return FourDFunctionResults.Unwrap(root);
    }

    public async Task<JsonElement> InvokeEntityFunctionAsync(object key, string functionName,
        IReadOnlyList<object?>? arguments = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(functionName);
        var body = FourDJson.ToElement(arguments ?? Array.Empty<object?>());
        var root = await _client.SendAsync(FourDRequest.Post(
            $"{EntityPath(Name, key)}/{EscapeSegment(functionName)}", body), ct).ConfigureAwait(false);
        return FourDFunctionResults.Unwrap(root);
    }

    internal static string EscapeSegment(string value) => Uri.EscapeDataString(value);

    internal static string EscapeKey(object key)
    {
        var text = key switch
        {
            null => throw new ArgumentNullException(nameof(key)),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => key.ToString()
        };
        return Uri.EscapeDataString(text ?? string.Empty);
    }

    /// <summary>
    /// 4D REST identifies an entity as <c>DataClass(key)</c>. A slash path such as
    /// <c>DataClass/1</c> is treated as an attribute name and returns HTTP 404 (verified on 21.2).
    /// </summary>
    internal static string EntityPath(string dataClass, object key) =>
        $"{EscapeSegment(dataClass)}({EscapeKey(key)})";

    internal static JsonElement NormalizeWriteBody(object value, string? stamp, object? key = null)
    {
        var element = value is JsonElement je ? je.Clone() : FourDJson.ToElement(value);
        if (element.ValueKind != JsonValueKind.Object) return element;
        if (string.IsNullOrEmpty(stamp) && key is null) return element;
        var dict = new Dictionary<string, object?>();
        foreach (var p in element.EnumerateObject()) dict[p.Name] = p.Value.Clone();
        if (!string.IsNullOrEmpty(stamp)) dict[FourDMetadata.Stamp] = stamp;
        if (key is not null)
        {
            var keyText = key switch
            {
                IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
                _ => key.ToString()
            };
            dict["__KEY"] = keyText;
        }
        return FourDJson.ToElement(dict);
    }

    internal static FourDEntitySetHandle? TryParseEntitySet(JsonElement root)
    {
        if (!FourDJson.TryGetProperty(root, "__entityset", out var es) || es.ValueKind != JsonValueKind.Object)
            return null;
        var uri = FourDJson.GetString(es, "uri") ?? FourDJson.GetString(es, "__uri") ??
                  FourDJson.GetString(es, "URI");
        if (string.IsNullOrEmpty(uri)) return null;
        var id = FourDJson.GetString(es, "id") ?? FourDJson.GetString(es, "__id");
        DateTimeOffset? expires = null;
        var exp = FourDJson.GetString(es, "expires") ?? FourDJson.GetString(es, "timeout");
        if (exp is not null && DateTimeOffset.TryParse(exp, out var parsed)) expires = parsed;
        return new FourDEntitySetHandle(uri!, id, expires, es.Clone());
    }
}

public static class FourDFunctionResults
{
    /// <summary>Unwraps provisional result envelopes (<c>result</c>/<c>value</c>) when present.</summary>
    public static JsonElement Unwrap(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Object &&
            FourDJson.TryGetProperty(root, "result", out var result) &&
            !FourDJson.TryGetProperty(root, "__STATUS", out _))
            return result.Clone();
        return root;
    }
}
