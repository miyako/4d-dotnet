using System.Runtime.CompilerServices;
using System.Text.Json;

namespace FourD.Core;

/// <summary>Fluent dynamic query builder. Parameters are always preserved as <c>$params</c>.</summary>
public sealed class FourDQueryBuilder
{
    private readonly IFourDClient _client;
    private readonly string _dataClass;
    private FourDQuery _query = new();

    public FourDQueryBuilder(IFourDClient client, string dataClass)
    {
        _client = client;
        _dataClass = dataClass;
    }

    public FourDQueryBuilder Where(string filter, params object?[] parameters)
    {
        _query = _query with { Filter = filter, Parameters = parameters };
        return this;
    }

    public FourDQueryBuilder OrderBy(string orderBy) { _query = _query with { OrderBy = orderBy }; return this; }
    public FourDQueryBuilder Top(int top) { _query = _query with { Top = top }; return this; }
    public FourDQueryBuilder Skip(int skip) { _query = _query with { Skip = skip }; return this; }
    public FourDQueryBuilder Limit(int limit) { _query = _query with { Limit = limit }; return this; }
    public FourDQueryBuilder Attributes(params string[] attributes) { _query = _query with { Attributes = attributes }; return this; }
    public FourDQueryBuilder Expand(params string[] relations) { _query = _query with { Expand = relations }; return this; }
    public FourDQueryBuilder Distinct(bool distinct = true) { _query = _query with { Distinct = distinct }; return this; }
    public FourDQueryBuilder Compute(string compute) { _query = _query with { Compute = compute }; return this; }
    public FourDQueryBuilder AsArray(bool asArray = true) { _query = _query with { AsArray = asArray }; return this; }
    public FourDQueryBuilder Raw(string key, string value)
    {
        var raw = new Dictionary<string, string>(_query.RawOptions, StringComparer.OrdinalIgnoreCase) { [key] = value };
        return new FourDQueryBuilder(_client, _dataClass) { _query = _query with { RawOptions = raw } };
    }

    public FourDQuery Build() => _query;

    public async Task<FourDPage<JsonElement>> ExecuteAsync(CancellationToken ct = default)
    {
        var dataClass = (FourDDataClass)_client.DataClass(_dataClass);
        return await dataClass.QueryAsync(_query, ct).ConfigureAwait(false);
    }

    public async IAsyncEnumerable<JsonElement> AsAsyncEnumerable(
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var skip = _query.Skip ?? 0;
        var pageSize = _query.Top ?? _query.Limit ?? 100;
        while (true)
        {
            var page = await ExecuteAsync(ct).ConfigureAwait(false);
            var items = page.Items;
            if (items.Count == 0) yield break;
            foreach (var item in items) yield return item;
            if (items.Count < pageSize) yield break;
            skip += items.Count;
            _query = _query with { Skip = skip };
        }
    }
}

/// <summary>Typed query wrapper that preserves fluent usage without a LINQ provider.</summary>
public sealed class FourDTypedQuery<T> where T : class
{
    private readonly IFourDClient _client;
    private readonly string _dataClass;
    private readonly Func<JsonElement, T> _convert;
    private FourDQuery _query = new();

    public FourDTypedQuery(IFourDClient client, string dataClass, Func<JsonElement, T> convert)
    {
        _client = client;
        _dataClass = dataClass;
        _convert = convert;
    }

    public FourDTypedQuery<T> Where(string filter, params object?[] parameters)
    {
        _query = _query with { Filter = filter, Parameters = parameters };
        return this;
    }
    public FourDTypedQuery<T> OrderBy(string orderBy) { _query = _query with { OrderBy = orderBy }; return this; }
    public FourDTypedQuery<T> Top(int top) { _query = _query with { Top = top }; return this; }
    public FourDTypedQuery<T> Skip(int skip) { _query = _query with { Skip = skip }; return this; }
    public FourDTypedQuery<T> Limit(int limit) { _query = _query with { Limit = limit }; return this; }
    public FourDTypedQuery<T> Attributes(params string[] attributes) { _query = _query with { Attributes = attributes }; return this; }
    public FourDTypedQuery<T> Expand(params string[] relations) { _query = _query with { Expand = relations }; return this; }
    public FourDTypedQuery<T> Distinct(bool distinct = true) { _query = _query with { Distinct = distinct }; return this; }
    public FourDTypedQuery<T> Compute(string compute) { _query = _query with { Compute = compute }; return this; }
    public FourDQuery Build() => _query;

    public async Task<FourDPage<T>> ExecuteAsync(CancellationToken ct = default)
    {
        var dataClass = (FourDDataClass)_client.DataClass(_dataClass);
        var page = await dataClass.QueryAsync(_query, ct).ConfigureAwait(false);
        return new FourDPage<T>
        {
            Items = page.Items.Select(_convert).ToArray(),
            Count = page.Count,
            First = page.First,
            IsTruncated = page.IsTruncated,
            EntitySet = page.EntitySet,
            Raw = page.Raw
        };
    }

    public async IAsyncEnumerable<T> AsAsyncEnumerable(
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var skip = _query.Skip ?? 0;
        var pageSize = _query.Top ?? _query.Limit ?? 100;
        while (true)
        {
            _query = _query with { Skip = skip };
            var page = await ExecuteAsync(ct).ConfigureAwait(false);
            if (page.Items.Count == 0) yield break;
            foreach (var item in page.Items) yield return item;
            if (page.Items.Count < pageSize) yield break;
            skip += page.Items.Count;
        }
    }

    public FourDEntitySet<T> AsEntitySet() => new(_client, _dataClass, _query, _convert);
}
