using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FourD.Core;

/// <summary>Serialization defaults and metadata helpers. Unknown fields are preserved as JsonElement.</summary>
public static class FourDJson
{
    public static readonly JsonSerializerOptions Options = CreateOptions();
    public static readonly JsonSerializerOptions IndentedOptions = CreateOptions(indented: true);

    private static JsonSerializerOptions CreateOptions(bool indented = false)
    {
        var o = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DictionaryKeyPolicy = null,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = indented,
            NumberHandling = JsonNumberHandling.AllowReadingFromString
        };
        o.Converters.Add(new FourDDateTimeConverter());
        o.Converters.Add(new FourDDateOnlyConverter());
        o.Converters.Add(new FourDDateTimeOffsetConverter());
        return o;
    }

    public static JsonElement Parse(byte[] body)
    {
        if (body.Length == 0) return EmptyObject();
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new FourDProtocolException("Response body is not valid JSON.", ex);
        }
    }

    public static JsonElement Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return EmptyObject();
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new FourDProtocolException("Payload is not valid JSON.", ex);
        }
    }

    public static JsonElement EmptyObject()
    {
        using var doc = JsonDocument.Parse("{}");
        return doc.RootElement.Clone();
    }

    public static JsonElement ToElement(object value, JsonSerializerOptions? options = null)
    {
        if (value is JsonElement element) return element;
        return JsonSerializer.SerializeToElement(value, value.GetType(), options ?? Options);
    }

    public static T? FromElement<T>(JsonElement element, JsonSerializerOptions? options = null) =>
        element.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
            ? default
            : element.Deserialize<T>(options ?? Options);

    public static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty(name, out value)) return true;
            foreach (var p in element.EnumerateObject())
            {
                if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    value = p.Value;
                    return true;
                }
            }
        }
        value = default;
        return false;
    }

    public static string? GetString(JsonElement element, string name) =>
        TryGetProperty(element, name, out var v)
            ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString()
            : null;

    public static long? GetInt64(JsonElement element, string name)
    {
        if (!TryGetProperty(element, name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n)) return n;
        return long.TryParse(v.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
    }

    /// <summary>Extracts entities from the known 4D collection envelopes or a bare array.</summary>
    public static IReadOnlyList<JsonElement> ExtractEntities(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array)
            return root.EnumerateArray().Select(e => e.Clone()).ToArray();
        foreach (var name in new[] { "__entity", "__entities", "__ENTITIES", "entities", "Entities", "result" })
        {
            if (TryGetProperty(root, name, out var v) && v.ValueKind == JsonValueKind.Array)
                return v.EnumerateArray().Select(e => e.Clone()).ToArray();
        }
        return [];
    }

    /// <summary>Unwraps <c>__entity</c> / singleton result envelopes when present.</summary>
    public static JsonElement UnwrapEntity(JsonElement root)
    {
        if (TryGetProperty(root, "__entity", out var e) && e.ValueKind == JsonValueKind.Object)
            return e.Clone();
        return root;
    }

    public static string? EntityKey(JsonElement entity) =>
        GetString(entity, "__KEY") ?? GetString(entity, "_key");

    public static string? EntityStamp(JsonElement entity) =>
        GetString(entity, "__STAMP") ?? GetString(entity, "_stamp");
}

public static class FourDMetadata
{
    public const string Key = "__KEY";
    public const string Stamp = "__STAMP";
    public const string Count = "__COUNT";
    public const string First = "__FIRST";
    public const string Entities = "__ENTITIES";
    public const string Status = "__STATUS";
    public const string Error = "__ERROR";
    public const string Deferred = "__deferred";
    public const string Entity = "__entity";

    private static readonly string[] Reserved = [Key, Stamp, Count, First, Entities, Status, Error, Deferred, Entity, "__GlobalStamp"];
    public static bool IsReserved(string name) => Reserved.Contains(name, StringComparer.OrdinalIgnoreCase);
}

/// <summary>Accepts 4D's exclamation-mark date/time values as well as ISO-8601 and empty markers.</summary>
public sealed class FourDDateTimeConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) return reader.GetDateTime();
        var text = reader.GetString();
        return FourDDateParser.ParseDateTime(text);
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value == DateTime.MinValue ? "0!0!0 0:0:0" : value.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture));
}

public sealed class FourDDateTimeOffsetConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) return reader.GetDateTimeOffset();
        var text = reader.GetString();
        if (string.IsNullOrEmpty(text) || text.StartsWith("0!0!0", StringComparison.Ordinal)) return DateTimeOffset.MinValue;
        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var dto))
            return dto;
        return new DateTimeOffset(FourDDateParser.ParseDateTime(text), TimeSpan.Zero);
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value == DateTimeOffset.MinValue ? "0!0!0 0:0:0" : value.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture));
}

public sealed class FourDDateOnlyConverter : JsonConverter<DateOnly>
{
    public override DateOnly Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var text = reader.GetString();
            if (string.IsNullOrEmpty(text) || text.StartsWith("0!0!0", StringComparison.Ordinal))
                return DateOnly.MinValue;
            var dt = FourDDateParser.ParseDateTime(text);
            return DateOnly.FromDateTime(dt);
        }
        return DateOnly.FromDateTime(reader.GetDateTime());
    }

    public override void Write(Utf8JsonWriter writer, DateOnly value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value == DateOnly.MinValue ? "0!0!0" : value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
}

/// <summary>Parser for provisional 4D date/time representations. Fixtures must confirm edge cases.</summary>
public static class FourDDateParser
{
    public static DateTime ParseDateTime(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return DateTime.MinValue;
        text = text.Trim();
        if (text.StartsWith("0!0!0", StringComparison.Ordinal)) return DateTime.MinValue;

        // 4D exclamation format: d!m!yyyy or d!m!yyyy H:m:s
        var exclamation = text.Split('!');
        if (exclamation.Length >= 3)
        {
            var datePart = exclamation[2].Trim();
            var timeText = string.Empty;
            var space = datePart.IndexOf(' ');
            if (space >= 0)
            {
                timeText = datePart[(space + 1)..].Trim();
                datePart = datePart[..space];
            }
            else if (exclamation.Length >= 4)
            {
                timeText = string.Join(":", exclamation.Skip(3)).Trim();
            }
            if (int.TryParse(exclamation[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var d) &&
                int.TryParse(exclamation[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var mo) &&
                int.TryParse(datePart, NumberStyles.Integer, CultureInfo.InvariantCulture, out var y))
            {
                var h = 0; var mi = 0; var s = 0;
                if (!string.IsNullOrEmpty(timeText))
                {
                    var t = timeText.Split(':');
                    if (t.Length > 0) int.TryParse(t[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out h);
                    if (t.Length > 1) int.TryParse(t[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out mi);
                    if (t.Length > 2) int.TryParse(t[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out s);
                }
                try { return new DateTime(y, mo, d, h, mi, s, DateTimeKind.Unspecified); }
                catch (ArgumentOutOfRangeException) { return DateTime.MinValue; }
            }
        }
        if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var parsed))
            return parsed;
        return DateTime.MinValue;
    }
}
