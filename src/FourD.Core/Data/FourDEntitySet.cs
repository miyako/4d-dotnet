using System.Runtime.CompilerServices;
using System.Text.Json;

namespace FourD.Core;

/// <summary>
/// Provisional ORDA entity-set support. Creation, continuation URI and release syntax must be
/// confirmed against a real server before this is treated as verified.
/// </summary>
public sealed class FourDEntitySet<T> : IFourDEntitySet<T> where T : class
{
    private readonly IFourDClient _client;
    private readonly string _dataClass;
    private readonly FourDQuery _query;
    private readonly Func<JsonElement, T> _convert;
    private readonly int _pageSize;
    private FourDEntitySetHandle? _handle;
    private FourDPage<T>? _firstPage;
    private bool _released;

    public FourDEntitySet(IFourDClient client, string dataClass, FourDQuery query,
        Func<JsonElement, T> convert, int pageSize = 100)
    {
        _client = client;
        _dataClass = dataClass;
        _query = query;
        _convert = convert;
        _pageSize = Math.Clamp(pageSize, 1, 1000);
    }

    public FourDEntitySetHandle Handle =>
        _handle ?? throw new InvalidOperationException("The entity set has not been created yet.");

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        if (_handle is not null) return;
        var options = FourDUri.QueryOptions(_query);
        options["$method"] = "entityset";
        var root = await _client.SendAsync(
            FourDRequest.Get(FourDDataClass.EscapeSegment(_dataClass)) with { Query = options }, ct)
            .ConfigureAwait(false);
        var handle = FourDDataClass.TryParseEntitySet(root) ??
                     throw new FourDProtocolException("Server did not return an entity-set descriptor.");
        _handle = handle;
        var items = FourDJson.ExtractEntities(root);
        _firstPage = new FourDPage<T>
        {
            Items = items.Select(_convert).ToArray(),
            Count = FourDJson.GetInt64(root, FourDMetadata.Count) ?? items.Count,
            First = FourDJson.GetInt64(root, FourDMetadata.First),
            EntitySet = handle,
            Raw = root
        };
    }

    public async Task<FourDPage<T>> GetPageAsync(int skip, int top, CancellationToken ct = default)
    {
        if (_handle is null) await InitializeAsync(ct).ConfigureAwait(false);
        if (_released) throw new ObjectDisposedException(nameof(FourDEntitySet<T>));
        if (skip == 0 && _firstPage is not null)
        {
            var first = _firstPage;
            _firstPage = null;
            return first with { IsTruncated = first.Items.Count >= top };
        }
        var query = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["$skip"] = skip.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["$top"] = top.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
        var root = await _client.SendAsync(FourDRequest.Get(_handle!.Uri) with { Query = query }, ct)
            .ConfigureAwait(false);
        var items = FourDJson.ExtractEntities(root);
        return new FourDPage<T>
        {
            Items = items.Select(_convert).ToArray(),
            Count = FourDJson.GetInt64(root, FourDMetadata.Count),
            First = FourDJson.GetInt64(root, FourDMetadata.First) ?? skip,
            IsTruncated = items.Count >= top,
            EntitySet = _handle,
            Raw = root
        };
    }

    public async IAsyncEnumerable<T> EnumerateAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        await InitializeAsync(ct).ConfigureAwait(false);
        var skip = 0;
        while (true)
        {
            var page = await GetPageAsync(skip, _pageSize, ct).ConfigureAwait(false);
            if (page.Items.Count == 0) yield break;
            foreach (var item in page.Items) yield return item;
            skip += page.Items.Count;
            if (page.Items.Count < _pageSize) yield break;
        }
    }

    public async Task ReleaseAsync(CancellationToken ct = default)
    {
        if (_released || _handle is null) return;
        _released = true;
        await _client.SendAsync(FourDRequest.Delete(_handle.Uri), ct).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        try { await ReleaseAsync().ConfigureAwait(false); }
        catch (Exception) { /* Cleanup is best-effort; the server expires the set. */ }
    }
}
