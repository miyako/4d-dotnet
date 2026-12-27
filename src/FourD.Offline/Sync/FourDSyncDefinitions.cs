using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FourD.Offline;

public sealed record FourDSyncDefinition
{
    public required string Name { get; init; }
    public string? Filter { get; init; }
    public IReadOnlyList<object?> FixedParameters { get; init; } = [];
    public IReadOnlyList<string> ParametersFromUserInfo { get; init; } = [];
    public IReadOnlyList<string> Attributes { get; init; } = [];
    public IReadOnlyList<string> Expand { get; init; } = [];
    public string? OrderBy { get; init; }
    public bool IncludeImages { get; init; }
    public int PageSize { get; init; } = 100;
    public bool ReconcileDeletions { get; init; } = true;

    public string ComputeHash()
    {
        var text = JsonSerializer.Serialize(new
        {
            Name, Filter, FixedParameters, ParametersFromUserInfo, Attributes, Expand, OrderBy,
            IncludeImages, PageSize, ReconcileDeletions
        }, FourDJson.Options);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }

    /// <summary>Resolves filter parameters explicitly from userInfo; values are never interpolated into filters.</summary>
    public IReadOnlyList<object?> ResolveParameters(FourDContext context)
    {
        var values = new List<object?>(FixedParameters);
        foreach (var path in ParametersFromUserInfo)
            values.Add(ResolvePath(context.UserInfo, path));
        return values;
    }

    private static object? ResolvePath(System.Text.Json.Nodes.JsonObject? userInfo, string path)
    {
        if (userInfo is null) throw new FourDOfflineException(
            $"Sync definition requires userInfo field '{path}', but no userInfo is available.");
        System.Text.Json.Nodes.JsonNode? node = userInfo;
        foreach (var segment in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (node is System.Text.Json.Nodes.JsonObject obj &&
                obj.TryGetPropertyValue(segment, out var next))
                node = next;
            else
                throw new FourDOfflineException($"userInfo field '{path}' was not found.");
        }
        return node is null ? null : node.Deserialize<object>(FourDJson.Options);
    }

    public FourDQuery ToQuery(FourDContext context) => new()
    {
        Filter = Filter,
        Parameters = ResolveParameters(context),
        Attributes = Attributes,
        Expand = Expand,
        OrderBy = OrderBy,
        Top = PageSize
    };
}

public sealed class FourDSyncDefinitionBuilder
{
    private FourDSyncDefinition _field;
    private FourDSyncDefinitionBuilder(FourDSyncDefinition definition) => _field = definition;
    internal static FourDSyncDefinitionBuilder Create(FourDSyncDefinition definition) => new(definition);

    public FourDSyncDefinitionBuilder Filter(string? filter)
    {
        _field = _field with { Filter = filter };
        return this;
    }
    public FourDSyncDefinitionBuilder ParametersFromUserInfo(params string[] fields)
    {
        _field = _field with { ParametersFromUserInfo = fields };
        return this;
    }
    public FourDSyncDefinitionBuilder FixedParameters(params object?[] values)
    {
        _field = _field with { FixedParameters = values };
        return this;
    }
    public FourDSyncDefinitionBuilder Attributes(params string[] attributes)
    {
        _field = _field with { Attributes = attributes };
        return this;
    }
    public FourDSyncDefinitionBuilder Expand(params string[] relations)
    {
        _field = _field with { Expand = relations };
        return this;
    }
    public FourDSyncDefinitionBuilder OrderBy(string? orderBy) { _field = _field with { OrderBy = orderBy }; return this; }
    public FourDSyncDefinitionBuilder IncludeImages(bool value = true) { _field = _field with { IncludeImages = value }; return this; }
    public FourDSyncDefinitionBuilder PageSize(int value) { _field = _field with { PageSize = Math.Clamp(value, 1, 1000) }; return this; }
    public FourDSyncDefinitionBuilder ReconcileDeletions(bool value = true) { _field = _field with { ReconcileDeletions = value }; return this; }
    internal FourDSyncDefinition Build() => _field;
}

/// <summary>Sync policy used for snapshots, preload and runtime pull. Defined once.</summary>
public sealed class FourDSyncOptions
{
    private readonly Dictionary<string, FourDSyncDefinition> _definitions = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, FourDSyncDefinition> Definitions => _definitions;

    public FourDSyncOptions Define(string dataClass, Action<FourDSyncDefinitionBuilder> configure)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataClass);
        var builder = FourDSyncDefinitionBuilder.Create(new FourDSyncDefinition { Name = dataClass });
        configure(builder);
        _definitions[dataClass] = builder.Build() with { Name = dataClass };
        return this;
    }

    public FourDSyncDefinition Get(string name) =>
        _definitions.TryGetValue(name, out var d)
            ? d
            : throw new KeyNotFoundException($"Sync definition '{name}' is not defined.");
}
