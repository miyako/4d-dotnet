using System.Text.Json;

namespace FourD.Core;

public interface IFourDSingleton
{
    string Name { get; }
    Task<JsonElement> GetAsync(CancellationToken ct = default);
    Task<JsonElement> InvokeAsync(string functionName, IReadOnlyList<object?>? arguments = null,
        CancellationToken ct = default);
}

public sealed class FourDSingleton : IFourDSingleton
{
    private readonly IFourDClient _client;
    public FourDSingleton(IFourDClient client, string name)
    {
        _client = client;
        Name = name;
    }

    public string Name { get; }

    public async Task<JsonElement> GetAsync(CancellationToken ct = default)
    {
        var root = await _client.SendAsync(
            FourDRequest.Get(FourDDataClass.EscapeSegment(Name)), ct).ConfigureAwait(false);
        return FourDJson.UnwrapEntity(root);
    }

    public async Task<JsonElement> InvokeAsync(string functionName,
        IReadOnlyList<object?>? arguments = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(functionName);
        var root = await _client.SendAsync(FourDRequest.Post(
            $"{FourDDataClass.EscapeSegment(Name)}/{FourDDataClass.EscapeSegment(functionName)}",
            FourDJson.ToElement(arguments ?? Array.Empty<object?>())), ct).ConfigureAwait(false);
        return FourDFunctionResults.Unwrap(root);
    }
}
