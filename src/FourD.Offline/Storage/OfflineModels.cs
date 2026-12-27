using System.Text.Json;

namespace FourD.Offline;

public sealed record FourDCachedEntity
{
    public required string DataClass { get; init; }
    public required string Key { get; init; }
    public string? Stamp { get; init; }
    public required JsonElement Json { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public bool Tombstone { get; init; }
}

public sealed record FourDSelectionState
{
    public required string Id { get; init; }
    public required string SyncDefinitionHash { get; init; }
    public IReadOnlyList<string> OrderedKeys { get; init; } = [];
    public long Count { get; init; }
    public DateTimeOffset RefreshedAt { get; init; }
}

public sealed record FourDSyncState
{
    public required string Definition { get; init; }
    public string? FilterHash { get; init; }
    public string? UserInfoHash { get; init; }
    public string? CatalogHash { get; init; }
    public DateTimeOffset? LastSuccess { get; init; }
    public string? LastError { get; init; }
    public string? Cursor { get; init; }
}

public sealed record FourDOperation
{
    public required string OperationId { get; init; }
    public required FourDOperationKind Kind { get; init; }
    public string? DataClass { get; init; }
    public string? ActionName { get; init; }
    public string? ContextJson { get; init; }
    public required JsonElement Parameters { get; init; }
    public required FourDOutboxState State { get; init; }
    public int Attempts { get; init; }
    public string? Error { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
}

public enum FourDOperationKind
{
    Create, Update, Delete, Function, Action
}

public enum FourDOutboxState
{
    Pending, Sending, Applied, Rejected, Edited, Conflict, Resolved, RetryScheduled, DeadLetter
}

public static class FourDOutboxTransitions
{
    private static readonly IReadOnlyDictionary<FourDOutboxState, IReadOnlySet<FourDOutboxState>> Allowed =
        new Dictionary<FourDOutboxState, IReadOnlySet<FourDOutboxState>>
        {
            [FourDOutboxState.Pending] = Set(FourDOutboxState.Sending),
            [FourDOutboxState.Sending] = Set(FourDOutboxState.Applied, FourDOutboxState.Rejected,
                FourDOutboxState.Conflict, FourDOutboxState.RetryScheduled, FourDOutboxState.DeadLetter),
            [FourDOutboxState.Rejected] = Set(FourDOutboxState.Edited, FourDOutboxState.DeadLetter),
            [FourDOutboxState.Edited] = Set(FourDOutboxState.Pending),
            [FourDOutboxState.Conflict] = Set(FourDOutboxState.Resolved, FourDOutboxState.DeadLetter),
            [FourDOutboxState.Resolved] = Set(FourDOutboxState.Pending),
            [FourDOutboxState.RetryScheduled] = Set(FourDOutboxState.Pending),
            [FourDOutboxState.Applied] = Set(),
            [FourDOutboxState.DeadLetter] = Set(FourDOutboxState.Pending)
        };

    private static IReadOnlySet<FourDOutboxState> Set(params FourDOutboxState[] states) =>
        new HashSet<FourDOutboxState>(states);

    public static bool CanTransition(FourDOutboxState from, FourDOutboxState to) =>
        Allowed.TryGetValue(from, out var targets) && targets.Contains(to);

    public static void EnsureTransition(FourDOutboxState from, FourDOutboxState to)
    {
        if (!CanTransition(from, to))
            throw new FourDOfflineException($"Illegal outbox transition {from} -> {to}.");
    }
}
