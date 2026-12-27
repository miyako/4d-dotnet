# Offline, snapshots and outbox

Offline data is stored in SQLite (`Microsoft.Data.Sqlite`) in one database file per partition.
The partition key is a SHA-256 hash of profile name, application name, user identity and
installation ID. Different users, installations or profiles never share a cache file.

## Cached reads and snapshots

`FourDOfflineManager.ReadCachedPageAsync` and `ReadCachedEntityAsync` work without a network
connection. `FourDSnapshotBuilder` creates a consistent snapshot by copying in the same database
and then replacing the target atomically, so a partially written file is never installed.

## Sync definitions

```csharp
var sync = new FourDSyncOptions()
    .Define("Customer", d => d
        .Filter("salesRep = :1")
        .ParametersFromUserInfo("salesRep")
        .OrderBy("name")
        .ReconcileDeletions(true));
```

Filter values are resolved only from `userInfo` or fixed parameters and are passed to
`$params`. A sync definition's hash includes its filter and parameter configuration, so a
changed definition uses a new selection. The stored selection is also invalidated when the
userInfo hash changes. Pulls run in an explicit `BEGIN IMMEDIATE` transaction; entities,
reconciliation deletes, selection and cursor are committed together. A failed pull rolls back
and does not advance the cursor.

`PullAsync` is a single page of the definition's `PageSize`; cursor persistence is provided as
the response raw body. Continuous paging is a caller concern until the server contract for
`__next` is captured.

## Durable outbox

`EnqueueAsync` writes a pending operation with its original request context (without session).
Operations are durable before returning. The outbox is **at-least-once**, not exactly-once.

States: `Pending -> Sending -> Applied | Rejected | Conflict | RetryScheduled | DeadLetter`.
`Rejected -> Edited -> Pending`, `Conflict -> Resolved -> Pending`, and `DeadLetter -> Pending`
are the only recovery routes. Illegal transitions throw.

- A rejected operation retains server error text and can be edited by the user and resubmitted.
- A conflict is never silently resolved with last-write-wins. The default resolver throws; the
  application must explicitly choose a resolution.
- `FourDOutboxProcessor` claims an operation atomically before sending. An operation that might
  have reached the server when a transport error occurs remains `RetryScheduled` (or dead-letter
  after the retry limit); replay can duplicate a create if the server does not support
  idempotency tokens. Document this to end users.

## Attachments

Attachments are recorded per operation; local paths and server upload IDs are kept separately
so a later resubmission can reuse a confirmed upload.
