namespace FourD.Core;

/// <summary>A deferred relation or media reference returned by the server.</summary>
public sealed record FourDMediaReference
{
    public required string DataClass { get; init; }
    public object? EntityKey { get; init; }
    public string? Attribute { get; init; }
    public Uri? Uri { get; init; }
    public System.Text.Json.JsonElement? Raw { get; init; }

    public static FourDMediaReference? TryCreate(string dataClass, object? key, string attribute,
        System.Text.Json.JsonElement raw)
    {
        if (!FourDJson.TryGetProperty(raw, "__deferred", out var deferred)) return null;
        var uri = FourDJson.GetString(deferred, "uri") ?? FourDJson.GetString(raw, "uri");
        return new FourDMediaReference
        {
            DataClass = dataClass, EntityKey = key, Attribute = attribute,
            Uri = uri is not null && Uri.TryCreate(uri, UriKind.RelativeOrAbsolute, out var u) ? u : null,
            Raw = raw.Clone()
        };
    }
}

public sealed record FourDMediaContent
{
    public required byte[] Bytes { get; init; }
    public string? ContentType { get; init; }
    public string? FileName { get; init; }
    public required Uri RequestUri { get; init; }
    public Stream OpenReadStream() => new MemoryStream(Bytes, writable: false);
}

public sealed record FourDUploadedFile
{
    public string? Id { get; init; }
    public string? FileName { get; init; }
    public string? ContentType { get; init; }
    public long Size { get; init; }
    public System.Text.Json.JsonElement Raw { get; init; }
}
