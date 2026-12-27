using System.Text.Json;

namespace FourD.Offline;

public interface IFourDActionExecutor
{
    Task ExecuteAsync(FourDOperation operation, IFourDClient client, CancellationToken ct);
}

public sealed class FourDOutboxProcessorOptions
{
    public int MaxAttempts { get; init; } = 5;
    public int BatchSize { get; init; } = 50;
}

/// <summary>
/// Drains the durable outbox at-least-once. Without server-side deduplication retries can duplicate
/// effects; never claim exactly-once delivery.
/// </summary>
public sealed class FourDOutboxProcessor
{
    private readonly IFourDClient _client;
    private readonly FourDOfflineStore _store;
    private readonly FourDOutboxProcessorOptions _options;
    private readonly IFourDActionExecutor? _actionExecutor;

    public FourDOutboxProcessor(IFourDClient client, FourDOfflineStore store,
        FourDOutboxProcessorOptions? options = null, IFourDActionExecutor? actionExecutor = null)
    {
        _client = client;
        _store = store;
        _options = options ?? new FourDOutboxProcessorOptions();
        _actionExecutor = actionExecutor;
    }

    public event EventHandler<FourDOperation>? OperationStateChanged;

    public async Task ProcessAsync(CancellationToken ct = default)
    {
        // RetryScheduled -> Pending before attempting; never silently drops work.
        foreach (var scheduled in await _store.GetOperationsAsync(FourDOutboxState.RetryScheduled,
                     _options.BatchSize, ct).ConfigureAwait(false))
            await _store.ResubmitAsync(scheduled.OperationId, ct).ConfigureAwait(false);

        var pending = await _store.GetOperationsAsync(FourDOutboxState.Pending, _options.BatchSize, ct)
            .ConfigureAwait(false);
        foreach (var operation in pending)
        {
            ct.ThrowIfCancellationRequested();
            if (!await _store.TryBeginSendAsync(operation.OperationId, ct).ConfigureAwait(false)) continue;
            try
            {
                await ExecuteAsync(operation, ct).ConfigureAwait(false);
                await _store.TransitionAsync(operation.OperationId, FourDOutboxState.Applied, null, ct)
                    .ConfigureAwait(false);
                OperationStateChanged?.Invoke(this, operation with { State = FourDOutboxState.Applied });
            }
            catch (FourDValidationException ex)
            {
                await _store.TransitionAsync(operation.OperationId, FourDOutboxState.Rejected, ex.Message, ct)
                    .ConfigureAwait(false);
                OperationStateChanged?.Invoke(this, operation with { State = FourDOutboxState.Rejected });
            }
            catch (FourDNotFoundException ex)
            {
                await _store.TransitionAsync(operation.OperationId, FourDOutboxState.Rejected, ex.Message, ct)
                    .ConfigureAwait(false);
                OperationStateChanged?.Invoke(this, operation with { State = FourDOutboxState.Rejected });
            }
            catch (FourDConflictException ex)
            {
                await _store.TransitionAsync(operation.OperationId, FourDOutboxState.Conflict, ex.Message, ct)
                    .ConfigureAwait(false);
                OperationStateChanged?.Invoke(this, operation with { State = FourDOutboxState.Conflict });
            }
            catch (FourDPermissionException ex)
            {
                await _store.TransitionAsync(operation.OperationId, FourDOutboxState.DeadLetter, ex.Message, ct)
                    .ConfigureAwait(false);
                OperationStateChanged?.Invoke(this, operation with { State = FourDOutboxState.DeadLetter });
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var attempts = operation.Attempts + 1;
                var next = attempts >= _options.MaxAttempts
                    ? FourDOutboxState.DeadLetter
                    : FourDOutboxState.RetryScheduled;
                await _store.TransitionAsync(operation.OperationId, next, ex.Message, ct).ConfigureAwait(false);
                OperationStateChanged?.Invoke(this, operation with { State = next, Error = ex.Message });
            }
        }
    }

    private async Task ExecuteAsync(FourDOperation operation, CancellationToken ct)
    {
        var dataClass = operation.DataClass;
        switch (operation.Kind)
        {
            case FourDOperationKind.Create:
                RequireDataClass(dataClass, operation);
                await _client.DataClass(dataClass!).CreateAsync(operation.Parameters, ct).ConfigureAwait(false);
                break;
            case FourDOperationKind.Update:
                RequireDataClass(dataClass, operation);
                await _client.DataClass(dataClass!).UpdateAsync(
                    GetRequired(operation.Parameters, "key"),
                    GetOptional(operation.Parameters, "patch") ?? operation.Parameters,
                    GetOptional(operation.Parameters, "stamp")?.ToString(), ct).ConfigureAwait(false);
                break;
            case FourDOperationKind.Delete:
                RequireDataClass(dataClass, operation);
                await _client.DataClass(dataClass!).DeleteAsync(GetRequired(operation.Parameters, "key"),
                    GetOptional(operation.Parameters, "stamp")?.ToString(), ct).ConfigureAwait(false);
                break;
            case FourDOperationKind.Function:
                RequireDataClass(dataClass, operation);
                await _client.DataClass(dataClass!).InvokeFunctionAsync(
                    operation.ActionName ?? throw new FourDOfflineException("Function operation has no function name."),
                    operation.Parameters.ValueKind == JsonValueKind.Array
                        ? operation.Parameters.EnumerateArray().Select(e => (object?)e).ToArray()
                        : null, ct).ConfigureAwait(false);
                break;
            case FourDOperationKind.Action:
                if (_actionExecutor is null)
                    throw new FourDOfflineException(
                        "No action executor is configured; leave action operations in the outbox until one is supplied.");
                await _actionExecutor.ExecuteAsync(operation, _client, ct).ConfigureAwait(false);
                break;
        }
    }

    private static void RequireDataClass(string? dataClass, FourDOperation operation)
    {
        if (string.IsNullOrWhiteSpace(dataClass))
            throw new FourDOfflineException($"Operation {operation.OperationId} has no data class.");
    }

    private static JsonElement GetRequired(JsonElement element, string name) =>
        FourDJson.TryGetProperty(element, name, out var value)
            ? value.Clone()
            : throw new FourDValidationException($"Outbox parameters are missing '{name}'.");

    private static JsonElement? GetOptional(JsonElement element, string name) =>
        FourDJson.TryGetProperty(element, name, out var value) ? value.Clone() : null;
}

public sealed record FourDConflict
{
    public required string OperationId { get; init; }
    public string? DataClass { get; init; }
    public string? EntityKey { get; init; }
    public JsonElement? Base { get; init; }
    public JsonElement? Local { get; init; }
    public JsonElement? Server { get; init; }
    public string? Message { get; init; }
}

public enum FourDConflictResolution
{
    KeepLocal,
    KeepServer,
    Merge
}

public interface IFourDConflictResolver
{
    Task<JsonElement> ResolveAsync(FourDConflict conflict, FourDConflictResolution resolution,
        CancellationToken ct = default);
}

/// <summary>Default resolver requires an explicit decision; last-write-wins is never automatic.</summary>
public sealed class FourDExplicitConflictResolver : IFourDConflictResolver
{
    public Task<JsonElement> ResolveAsync(FourDConflict conflict, FourDConflictResolution resolution,
        CancellationToken ct = default)
    {
        var result = resolution switch
        {
            FourDConflictResolution.KeepLocal => conflict.Local ?? conflict.Base ?? FourDJson.EmptyObject(),
            FourDConflictResolution.KeepServer => conflict.Server ?? conflict.Base ?? FourDJson.EmptyObject(),
            FourDConflictResolution.Merge => Merge(conflict),
            _ => throw new ArgumentOutOfRangeException(nameof(resolution))
        };
        return Task.FromResult(result);
    }

    private static JsonElement Merge(FourDConflict conflict)
    {
        if (conflict.Base is not { ValueKind: JsonValueKind.Object } baseObj ||
            conflict.Local is not { ValueKind: JsonValueKind.Object } local ||
            conflict.Server is not { ValueKind: JsonValueKind.Object } server)
            return FourDJson.EmptyObject();
        var merged = new Dictionary<string, JsonElement>();
        foreach (var p in baseObj.EnumerateObject())
        {
            var baseValue = p.Value;
            local.TryGetProperty(p.Name, out var localValue);
            server.TryGetProperty(p.Name, out var serverValue);
            // Fields changed only locally keep local; changed only remotely keep server; both -> server wins here
            // only as an explicit merge result (the app should usually supply a domain-specific resolver).
            if (!ElementEquals(baseValue, localValue) && ElementEquals(baseValue, serverValue))
                merged[p.Name] = localValue;
            else if (!ElementEquals(baseValue, serverValue))
                merged[p.Name] = serverValue;
        }
        foreach (var p in local.EnumerateObject())
            if (!merged.ContainsKey(p.Name) && !baseObj.TryGetProperty(p.Name, out _))
                merged[p.Name] = p.Value;
        foreach (var p in server.EnumerateObject())
            if (!merged.ContainsKey(p.Name) && !baseObj.TryGetProperty(p.Name, out _))
                merged[p.Name] = p.Value;
        return FourDJson.ToElement(merged);
    }

    private static bool ElementEquals(JsonElement a, JsonElement b) =>
        a.ValueKind == JsonValueKind.Undefined || b.ValueKind == JsonValueKind.Undefined
            ? a.ValueKind == b.ValueKind
            : a.GetRawText() == b.GetRawText();
}

/// <summary>Composite resolver that routes manual conflicts to the caller and records the decision.</summary>
public sealed class FourDConflictCoordinator
{
    private readonly FourDOfflineStore _store;
    private readonly IFourDConflictResolver _resolver;

    public FourDConflictCoordinator(FourDOfflineStore store, IFourDConflictResolver? resolver = null)
    {
        _store = store;
        _resolver = resolver ?? new FourDExplicitConflictResolver();
    }

    public async Task ResolveAsync(FourDOperation operation, FourDConflict conflict,
        FourDConflictResolution resolution, CancellationToken ct = default)
    {
        if (operation.State != FourDOutboxState.Conflict)
            throw new FourDOfflineException("Operation is not in a conflict state.");
        var merged = await _resolver.ResolveAsync(conflict, resolution, ct).ConfigureAwait(false);
        await _store.EditConflictAsync(operation.OperationId, merged, ct).ConfigureAwait(false);
        await _store.TransitionAsync(operation.OperationId, FourDOutboxState.Resolved, null, ct).ConfigureAwait(false);
        await _store.ResubmitAsync(operation.OperationId, ct).ConfigureAwait(false);
    }
}
