using System.Text.Json;

namespace FourD.Core;

public enum FourDActionScope { Entity, Table, Selection }
public enum FourDActionOfflinePolicy { Queue, Reject, ServerOnly }

public enum FourDActionControl
{
    Text, Email, Phone, Password, Url, PostalCode, Multiline, Barcode, Number, Integer,
    Percentage, Date, Time, Duration, Boolean, Image, Signature, Choice
}

public sealed record FourDActionChoice(string? Value, string? Label, JsonElement? Raw = null);

public sealed record FourDActionParameter
{
    public required string Name { get; init; }
    public string? Label { get; init; }
    public string? Help { get; init; }
    public FourDActionControl Control { get; init; } = FourDActionControl.Text;
    public bool Mandatory { get; init; }
    public JsonElement? DefaultValue { get; init; }
    public string? Placeholder { get; init; }
    public bool Sensitive { get; init; }
    public IReadOnlyList<FourDActionChoice> Choices { get; init; } = [];
    public JsonElement? Raw { get; init; }
}

/// <summary>Action metadata model. Callers supply it from a captured manifest, never from guesses.</summary>
public sealed record FourDActionDefinition
{
    public required string Name { get; init; }
    public string? Icon { get; init; }
    public string? ShortLabel { get; init; }
    public string? LongLabel { get; init; }
    public required string DataClass { get; init; }
    public FourDActionScope Scope { get; init; } = FourDActionScope.Entity;
    public IReadOnlyList<FourDActionParameter> Parameters { get; init; } = [];
    public FourDActionOfflinePolicy OfflinePolicy { get; init; } = FourDActionOfflinePolicy.ServerOnly;
    public JsonElement? Raw { get; init; }
}

/// <summary>Structured action result. Wire casing must be confirmed by a captured fixture.</summary>
public sealed record FourDActionResult(
    bool Success,
    string? StatusText = null,
    bool DataSynchro = false,
    bool Close = false,
    IReadOnlyDictionary<string, string[]>? ParameterErrors = null,
    JsonElement? RawResult = null);
