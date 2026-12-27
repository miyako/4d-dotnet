# FourD .NET SDK — Developer Implementation Specification

**Status:** Proposed implementation specification  
**Target:** .NET developers; first-class .NET MAUI integration  
**Protocols:** 4D REST/ORDA, plus a separately verified QMobile compatibility profile

## 1. Product definition

Build an importable, idiomatic .NET SDK for native .NET MAUI applications backed by 4D Server through the 4D REST API. The SDK must remain usable from ordinary .NET applications and must be delivered as modular NuGet packages, not as a generated application.

The SDK provides:
- HTTP transport, URI construction, serialization and structured errors.
- Authentication strategies, session lifecycle and secure persistence.
- Catalog/schema discovery and ORDA dataclass/entity/selection/entity-set operations.
- Queries, CRUD, exposed functions, singletons, uploads and authenticated media downloads.
- Immutable user, application, device, profile and navigation context.
- Optional offline cache, embedded snapshots, synchronization, durable outbox and conflict handling.
- Optional QMobile authentication/actions/context/WebView bridge, only where wire contracts are verified.
- Catalog-driven typed model/client generation.
- Optional MAUI DI, lifecycle, platform adapters, controls and templates.

The app developer owns navigation, pages, view models, presentation and app-specific business logic. 4D Server remains authoritative for business rules and permissions.

### Non-goals
Do not generate a whole app from a 4D project; require MAUI for the core; represent QMobile-specific operations as standard REST; promise exactly-once offline execution without server-side deduplication; implement a full LINQ provider in v1; silently apply last-write-wins; or invent undocumented endpoints.

## 2. Architecture

### 2.1 Packages

| Package | Target | Responsibility |
|---|---|---|
| `FourD.Core` | `net8.0;net10.0` subject to support review | Pure .NET REST/ORDA, transport, auth/session, catalog, data, functions, context, errors |
| `FourD.Maui` | MAUI-supported TFMs | DI, SecureStorage, Preferences, Connectivity, DeviceInfo, lifecycle, Shell and WebView adapters |
| `FourD.Offline` | `net8.0;net10.0` | SQLite cache, snapshots, sync definitions, outbox, conflicts/rejected tasks |
| `FourD.CodeGen` | Roslyn generator | Typed dataclasses, entities, selections, functions and action models |
| `FourD.CodeGen.Tool` | .NET tool | Catalog acquisition, validation and codegen CLI |
| `FourD.Maui.Controls` | MAUI-supported TFMs | Optional action forms, login/verification, sync and outbox controls |
| `FourD.Templates` | .NET templates | `dotnet new fourd-maui` and sample templates |

`FourD.Core` must not reference MAUI, platform APIs or SQLite. Core tests must run without a MAUI workload. Maui depends on Core. Offline depends on Core; Maui supplies lifecycle wiring. Controls are optional.

### 2.2 Protocol profiles

**REST profile**
- Implements documented `/rest` and ORDA behavior.
- Supports directory authentication, exposed functions, catalog, data, media and uploads as supported by the target server.
- Does not claim to invoke `On Mobile App Authentication` or `On Mobile App Action`.
- Custom application actions may call explicitly exposed server functions.

**QMobile profile**
- Implements mobile-specific authentication, action, context, sync and WebView contracts.
- Requires request/response fixtures captured from real 4D Server and, where relevant, the official mobile runtime.
- Is versioned against tested 4D Server and mobile project versions.
- Each operation remains disabled/unavailable until its wire contract is verified.

Profiles may share domain models but must not conflate wire protocols.

### 2.3 Dependency flow

```mermaid
flowchart TD
    App["Developer MAUI app"] --> Controls["FourD.Maui.Controls (optional)"]
    App --> Maui["FourD.Maui"]
    App --> Offline["FourD.Offline (optional)"]
    Controls --> Core["FourD.Core"]
    Maui --> Core
    Offline --> Core
    Core --> REST["REST / ORDA"]
    Core --> QM["QMobile profile (verified only)"]
    REST --> Server["4D Server"]
    QM --> Server
    Tool["CodeGen CLI"] --> Generator["CodeGen"]
    Generator --> App
```

### 2.4 Repository layout

```text
fourd-dotnet/
├── FourD.DotNet.sln
├── Directory.Build.props
├── Directory.Packages.props
├── global.json
├── README.md / LICENSE / CHANGELOG.md
├── docs/
│   ├── DESIGN.md
│   ├── getting-started.md
│   ├── architecture.md
│   ├── authentication.md
│   ├── context.md
│   ├── catalog-and-orda.md
│   ├── offline-and-sync.md
│   ├── qmobile-compatibility.md
│   ├── security.md
│   └── compatibility/
├── contracts/{rest,qmobile,fixtures,schemas}/
├── src/
│   ├── FourD.Core/{Abstractions,Configuration,Transport,Authentication,Sessions,Context,Catalog,Data,Functions,Media,Serialization,Errors,Diagnostics}/
│   ├── FourD.Maui/{DependencyInjection,Storage,Device,Lifecycle,Navigation,WebView}/
│   ├── FourD.Offline/{Storage,Cache,Snapshots,Sync,Outbox,Conflicts}/
│   ├── FourD.CodeGen/
│   ├── FourD.CodeGen.Tool/
│   ├── FourD.Maui.Controls/
│   └── FourD.Templates/
├── tests/{FourD.Core.Tests,FourD.Protocol.Tests,FourD.Offline.Tests,FourD.CodeGen.Tests,FourD.Maui.Tests,FourD.Integration.Tests,TestServer}/
├── samples/{ConsoleSample,MauiSample}/
└── eng/{scripts,protocol-capture}/
```

Retain the preliminary `FourD.Rest` code as a prototype/reference. Refactor its useful transport/data code into these package boundaries; do not promote it unchanged.

## 3. Public developer experience

### 3.1 MAUI registration

```csharp
using FourD.Core;
using FourD.Maui;

var builder = MauiApp.CreateBuilder();

builder
    .UseMauiApp<App>()
    .UseFourD(options =>
    {
        options.AddProfile("production", profile =>
        {
            profile.ServerUri = new Uri("https://example.com/rest/");
            profile.Protocol = FourDProtocol.Rest;
            profile.Authentication = FourDAuthentication.Directory();
            profile.Session.Persistence = FourDSessionPersistence.Secure;
            profile.Offline.Mode = FourDOfflineMode.OfflineFirst;
        });
        options.DefaultProfile = "production";
    });

return builder.Build();
```

Exact fluent syntax may change, but named profiles, default profile, explicit protocol/authentication, session persistence and optional offline policy are contractual concepts. A profile represents an environment/application, not a user. Never reuse a session or offline partition across profiles or identities.

### 3.2 Typed and dynamic access

```csharp
public sealed class CustomersViewModel(AppDataStore store)
{
    public IReadOnlyList<Customer> Customers { get; private set; } = [];

    public async Task LoadAsync(CancellationToken ct)
    {
        var result = await store.Customer.Query()
            .Where("name = :1", "Acme")
            .OrderBy("name asc").Top(50).ExecuteAsync(ct);
        Customers = result.Items;
    }
}
```

Dynamic API must work without generated code:

```csharp
var page = await client.DataClass("Customer").QueryAsync(
    new FourDQuery {
        Filter = "name = :1", Parameters = ["Acme"],
        OrderBy = "name asc", Top = 50,
        Attributes = ["name", "city", "salesperson.name"]
    }, ct);
```

Generated clients are idiomatic C#. A future LINQ subset may be added; v1 must not imply arbitrary C# expressions translate to 4D filters.

### 3.3 Raw escape hatch

```csharp
JsonElement result = await client.SendAsync(
    FourDRequest.Get("$catalog/$all"), ct);
Uri uri = client.BuildUri("$catalog");
```

Raw requests still pass through session, security, diagnostics and error handling. Restrict arbitrary-origin requests to prevent credential leakage.

## 4. Core contracts

### 4.1 Client API

```csharp
public interface IFourDClient
{
    FourDProfile Profile { get; }
    IFourDSession Session { get; }
    IFourDContextAccessor Context { get; }
    IFourDCatalog Catalog { get; }
    IFourDDataClass DataClass(string name);
    IFourDSingleton Singleton(string name);
    Uri BuildUri(string relativePath);
    Task<JsonElement> SendAsync(FourDRequest request,
        CancellationToken cancellationToken = default);
}
```

Profile options: normalized REST root URI, protocol profile, auth strategy, request/per-operation timeouts, serializer options/type-info resolver, retry policy, diagnostics, development-only HTTP opt-in, optional certificate/public-key pinning, app/device metadata and safe profile-scoped headers. Validate at startup. HTTPS is mandatory by default.

### 4.2 Transport

`IFourDTransport` is the only HTTP sender. It builds requests from the normalized base URI; attaches profile-scoped cookies and approved headers; captures/rotates cookies; enforces same-origin for deferred media URLs; applies timeout/cancellation; returns response metadata/content; emits redacted diagnostics; and avoids global mutable per-user headers.

Use `IHttpClientFactory` where practical. Cookie containers must be scoped to profile and identity. Each request captures an immutable context snapshot.

### 4.3 Serialization

Use `System.Text.Json`. Preserve exact 4D attribute names and metadata including `__KEY`, `__STAMP`, `__COUNT`, `__FIRST`, `__ENTITIES`, `__STATUS`, `__ERROR` and `__deferred`. Support `JsonElement`/`JsonNode` for unknown fields and source-generated metadata for trimming/Native AOT. Date/time converters must be based on captured fixtures.

The prototype converter covers examples such as `d!m!yyyy`, `0!0!0` and ISO dates, but is not complete until tested against real responses. Do not assume every 4D date/time value shares one representation.

## 5. Authentication and sessions

### 5.1 Strategies

| Strategy | Meaning | Boundary |
|---|---|---|
| Directory login | REST `$directory/login` | REST; verify headers and version behavior |
| Exposed `authentify()` | Application ORDA function, e.g. `$catalog/authentify` | Configurable function; app-specific success semantics |
| Guest | QMobile `On Mobile App Authentication` with empty email | QMobile only; verify |
| Email/mobile | QMobile app/device/team/language/session payload | QMobile only; verify |
| Custom | Bearer/OIDC exchange or exposed function/singleton | Extensible strategy |

Do not conflate directory login and app-defined `authentify()`; their request and success semantics differ.

### 5.2 State

```csharp
public enum FourDAuthenticationState
{
    SignedOut, Authenticating, Authenticated,
    PendingVerification, Denied, SessionExpired
}
```

Return state, user identity if supplied, dynamic `userInfo`, status text, verification requirements/data, session metadata and profile identity. Email is not proof of authentication; trust only server-confirmed state.

### 5.3 Cookie/session requirements

The prototype identifies `WASID4D` as the session cookie. Capture `Set-Cookie`, resend on subsequent requests, support rotation/expiry, isolate by profile/identity, persist only through secure storage, support restore/clear, prevent login stampedes, expose expiry events and make re-auth single-flight.

Do not replay non-idempotent operations after expiry unless known unprocessed or protected by idempotency. The prototype's one-time retry after HTTP 401 is only a starting point; verify actual 4D expiry behavior, which may not always be HTTP 401.

### 5.4 Logout and secure storage

Logout may call a configured server function, then clear local cookie/session, identity and `userInfo`, optionally clear the offline partition, and raise events. Do not claim server invalidation unless confirmed.

`FourD.Maui` supplies `IFourDSecureStore` using `SecureStorage`. Store session material and a random persistent installation ID. Never store passwords in preferences/plain files. Avoid hardware identifiers.

## 6. Context management

### 6.1 Model

```csharp
public sealed record FourDContext
{
    public required string ProfileName { get; init; }
    public FourDSession? Session { get; init; }
    public FourDUser? User { get; init; }
    public JsonObject? UserInfo { get; init; }
    public FourDDeviceInfo? Device { get; init; }
    public FourDApplicationInfo? Application { get; init; }
    public string? Language { get; init; }
    public FourDNavigationContext? Navigation { get; init; }
    public required string CorrelationId { get; init; }
}

public sealed record FourDNavigationContext(
    string DataClass, object? EntityPrimaryKey = null,
    string? RelationName = null, object? ParentPrimaryKey = null,
    string? ParentRelationName = null, string? ParentDataClass = null);
```

### 6.2 Rules

- Immutable snapshot per request; in-flight calls cannot be mutated by later identity/profile/navigation changes.
- `IFourDContextAccessor.Current` plus disposable/async-disposable scopes.
- Shell route parameters may populate navigation context; view models may set it explicitly.
- Partition offline data by profile, app, authenticated user and installation identity.
- Changed `userInfo` invalidates dependent sync definitions.
- Expose context/auth/session/userInfo/sync change events without forcing a reactive framework.

QMobile context includes dataclass, entity primary key, relation, parent key, parent relation and parent dataclass. The studied Open URL contract uses `X-QMobile-Context` with base64 JSON. Implement only in QMobile after fixture verification.

## 7. Catalog and schema

```csharp
public interface IFourDCatalog
{
    Task<FourDCatalog> GetAsync(CancellationToken ct = default);
    Task<JsonElement> GetAllAsync(CancellationToken ct = default);
    Task<FourDDataClassInfo> GetDataClassAsync(string name,
        CancellationToken ct = default);
    Task RefreshAsync(CancellationToken ct = default);
}
```

Support `$catalog`, `$catalog/$all`, individual dataclass entries, attributes, relations and exposed functions where returned. Preserve unknown fields; cache by profile/schema hash; detect schema drift before typed operations and sync; support codegen from snapshots. Catalog metadata is not authorization.

## 8. ORDA data API

Expose `IFourDDataClass`, `IFourDEntity`, `IFourDEntitySelection<T>`, `IFourDEntitySet<T>`, `FourDQuery`, `FourDPage<T>` and deferred relation/media references. Entity identity is dataclass plus `__KEY`; use `__STAMP` for optimistic concurrency where supported. Dynamic and typed APIs coexist.

### 8.1 Query mapping

| REST parameter | SDK property |
|---|---|
| `$filter` | `Filter` |
| `$params` | `Parameters` |
| `$orderby` | `OrderBy` |
| `$skip` | `Skip` |
| `$top` / `$limit` | `Top` / `Limit` (version-aware) |
| `$attributes` | `Attributes` |
| `$expand` | `Expand` |
| `$distinct` | `Distinct` |
| `$compute` | `Compute` |
| `$asArray` | `AsArray` |
| `$queryplan` | `QueryPlan` |
| `$querypath` | `QueryPath` |

Do not emit unsupported parameters for a selected server profile. Prefer parameterized filters and preserve raw query options. The prototype notes `=` may treat `@` as wildcard, so exact email matching may require `===`; document and test, do not silently rewrite.

### 8.2 Paging/entity sets

Support single-page, skip/top, `IAsyncEnumerable<T>` and optional entity-set enumeration. The prototype uses `$method=entityset`, returned URI, page retrieval and release. Treat as provisional until real responses verify creation, URI/id extraction, timeout and release syntax.

Support cancellation at page boundaries, deterministic cleanup in `finally`, configurable page size, bounded memory and preservation of `__COUNT`, `__FIRST`, entity-set metadata/global stamp. Recreate expired sets only if original query/order is retained.

### 8.3 Entity operations and relations

Implement get by key, create, partial update, delete, lock/unlock and batch/atomic operations where supported. Include `__KEY`/`__STAMP` as required; prefer partial updates. Stale stamps become structured conflicts. Do not assume delete has identical stamp protection; server-side function may be needed.

Support expanded/deferred relations, lazy fetch, relation context and deferred media. Never expand all relations by default.

## 9. Functions, uploads and media

Support DataStore, dataclass, entity, selection and singleton functions. Example:

```csharp
JsonElement result = await client.Singleton("Settings")
    .InvokeAsync("GetConfiguration", arguments, ct);
```

Generated methods wrap the dynamic API. Verify path, method, argument and result envelopes per function type. The prototype's JSON-array POST and `result` unwrapping are provisional unless confirmed.

Expose stream-based upload:

```csharp
FourDUploadedFile uploaded = await client.UploadAsync(
    stream, fileName, contentType, ct);
```

The prototype uses `$upload?$rawPict=true` and reads an `ID` for image upload; do not treat this as universal. Verify body format, MIME, flags, response, size and session behavior. Core accepts streams; MAUI may wrap FilePicker/MediaPicker.

Media downloads support authenticated streaming, same-origin enforcement, cancellation, optional cache and supported `$binary`, `$imageformat`, `$version`, `$expand` options. Provide byte/stream-backed MAUI image source because ordinary URI image source may not authenticate.

## 10. Actions and QMobile parity

Actions are a mobile capability, not automatically standard REST.

### 10.1 Action metadata

```csharp
public sealed record FourDActionDefinition
{
    public required string Name { get; init; }
    public string? Icon { get; init; }
    public string? ShortLabel { get; init; }
    public string? LongLabel { get; init; }
    public required string DataClass { get; init; }
    public FourDActionScope Scope { get; init; }
    public IReadOnlyList<FourDActionParameter> Parameters { get; init; } = [];
    public FourDActionOfflinePolicy OfflinePolicy { get; init; }
}
```

Parameters support name, label/help, control type, mandatory/default, constraints/validation, placeholder, static/dynamic choices, sensitive marker and serialization metadata. Scope includes entity and table/selection where supported.

Model preset Add, Edit, Delete, Share, Sort and Open URL. Optional MAUI editors cover text/email/phone/password/URL/postal/multiline, barcode, number/integer/percentage, date/time/duration, boolean, image, signature and choices.

### 10.2 Results and protocol boundary

```csharp
public sealed record FourDActionResult(
    bool Success, string? StatusText, bool DataSynchro, bool Close,
    IReadOnlyDictionary<string, string[]> ParameterErrors,
    JsonElement? RawResult = null);
```

Return structured results, not a boolean. `dataSynchro` requests refresh; close controls form closure. Wire names/casing must match captured contracts.

REST actions may call configured exposed functions and are app-level conveniences. QMobile actions invoke native mobile contracts only after fixtures prove them. Never market a REST function call as `On Mobile App Action` parity.

A MAUI WebView host may support configured action URLs, verified context header and bridge semantics corresponding to `$4d.mobile.dismiss()`, `$4d.mobile.status(message)` and `$4d.mobile.logger`. Restrict origins, manage lifecycle/disposal, redact logs, and verify bridge details against the official runtime.

## 11. Offline storage and synchronization

Offline is optional in `FourD.Offline`.

### 11.1 Modes

```csharp
public enum FourDOfflineMode
{
    OnlineOnly, CacheRead, OfflineFirst, EmbeddedSnapshot
}
```

| Mode | Behavior |
|---|---|
| `OnlineOnly` | No cache or queue |
| `CacheRead` | Read last cached data offline |
| `OfflineFirst` | Prefer local reads; queue eligible writes/actions |
| `EmbeddedSnapshot` | Seed from packaged SQLite, then sync |

### 11.2 Local schema

| Table | Purpose |
|---|---|
| `Entities` | Dataclass, key, stamp, JSON, update time, tombstone |
| `Selections` | Sync definition hash, ordered keys, count, refresh time |
| `Outbox` | Operation ID/kind, dataclass/action, context, parameters, state, attempts, error |
| `Attachments` | Local path, server upload ID, entity/outbox link, metadata |
| `SyncState` | Definition/filter/userInfo/catalog hashes, last success/error, cursor/stamp |
| `Metadata` | Schema version, partition identity, migration state |

Partition by profile, app, user and installation ID. Never expose one identity's cache to another.

### 11.3 Sync definitions and snapshots

Define a sync policy once for snapshot generation, preload, runtime pull and invalidation:

```csharp
options.Sync.Define("Customer", sync =>
{
    sync.Filter = "salespersonid = :1";
    sync.ParametersFromUserInfo = ["id"];
    sync.Attributes = ["name", "city", "salesperson"];
    sync.Expand = ["salesperson"];
    sync.OrderBy = "name asc";
    sync.IncludeImages = false;
});
```

Resolve parameters from `userInfo` explicitly; never interpolate untrusted values into filters.

Snapshot workflow: read catalog; evaluate sync definitions against a configured server; fetch selected data; produce versioned SQLite; record catalog/schema/profile hashes and generation time; package as MAUI asset; copy to app data at first launch; migrate before use. Never package editor secrets such as `key.mobileapp`.

### 11.4 Outbox state machine

```text
Pending -> Sending -> Applied
                   -> Rejected -> Edited -> Pending
                   -> Conflict -> Resolved -> Pending
                   -> RetryScheduled -> Pending
                   -> DeadLetter
```

Require durable operation IDs, enqueue-time context snapshot, retry count/error, editable rejected tasks, explicit conflict resolution, attachment dependency ordering, cancellation, safe shutdown and observable state. Never silently discard work.

Do not promise exactly-once. Without server deduplication, retries are at-least-once. Client operation IDs matter only if the server honors them.

### 11.5 Pull/delta sync

Default to filtered reconciliation. Plain REST has no universal change feed/tombstones for every dataclass. Potential sources: modified timestamp, server-exposed singleton change-feed function, or verified mobile delta contract.

The prototype explores `__GlobalStamp` and `__DeletedRecords`, but calls this unverified over `/rest`. Keep experimental until fixtures prove stamp semantics, deletion schema, ordering/snapshot consistency, pagination, cursor persistence and interrupted-sync recovery. Apply upserts/deletes transactionally; persist cursor only after commit.

### 11.6 Conflicts and lifecycle

Expose base/local/server values, identity/stamp, operation context and explicit resolver. Default to manual/domain-specific resolution; last-write-wins is opt-in.

Sync on explicit request, connectivity restoration, app resume, successful action requesting sync, or push refresh. Background work is best-effort and platform-limited; correctness depends on durable queue.

Offer encrypted SQLite; protect keys with secure storage. Sign-out policy explicitly retains, quarantines or wipes the partition.

## 12. MAUI integration

`FourD.Maui` adapts platform APIs without leaking MAUI types into Core. Provide DI, SecureStorage, Preferences for non-secrets, connectivity, device/app metadata, random installation ID, lifecycle, Shell context binding, FilePicker/MediaPicker, authenticated media-to-ImageSource and verified WebView bridge.

Do not own the app's Shell/routes/pages. Register named profiles with explicit client/session lifetimes: avoid accidental new server sessions per view model and avoid sharing mutable sessions across identities. Core async methods use `ConfigureAwait(false)`; UI dispatch belongs to the app.

Optional controls: login/verification, action form, parameter editors, outbox list, sync status and conflict review. All features remain callable without controls.

## 13. Code generation

Generate dataclass models, entity wrappers, selection types, relation properties, function interfaces/parameter/result types, singleton wrappers, action models where a manifest exists, serializer metadata and optional `AppDataStore`.

CLI accepts catalog JSON, optional action manifest, namespace/output, naming/nullability policy and target framework metadata. Command concepts:

```text
dotnet fourd catalog fetch --profile development --output catalog.json
dotnet fourd codegen --catalog catalog.json --namespace MyApp.FourD --output Generated/
dotnet fourd catalog diff --old catalog.json --new catalog.latest.json
```

Finalize exact syntax during implementation. Commands must be deterministic/scriptable. Preserve JSON names, handle C# keywords, emit nullable annotations, preserve unknown fields where useful, do not invent missing function signatures, use stable output and report schema changes. Compilation must not require a live server when a snapshot exists.

## 14. Errors, diagnostics and security

### 14.1 Errors

Provide `FourDException`, `FourDTransportException`, `FourDAuthenticationException`, `FourDSessionException`, `FourDPermissionException`, `FourDNotFoundException`, `FourDValidationException`, `FourDConflictException`, `FourDOfflineException`, `FourDProtocolException` and `FourDServerException`.

Preserve HTTP status, parsed 4D payload/status/error code, correlation ID, redacted operation metadata and inner exception. Inspect `__STATUS`/`__ERROR` even if HTTP status is ambiguous. Retain unknown payloads.

### 14.2 Retry and telemetry

Retry idempotent reads only with bounded backoff/cancellation. Queued writes retry through outbox policy. Never automatically replay non-idempotent direct calls. A 401 retry requires safe configured policy and single-flight. Do not retry validation, permission or conflict errors as transient.

Integrate `ILogger` and diagnostic events. Redact passwords, `WASID4D`/tokens, authorization headers, verification codes, sensitive action values and marked `userInfo` fields. Support correlation IDs; do not log entity payloads by default.

### 14.3 Network security

HTTPS by default; HTTP only for explicit development profiles. Same-origin restriction for deferred URL fetches. Optional pinning with rotation guidance. No secrets in source, query strings or logs. No hardware identifiers. Encrypt offline data when sensitive.

## 15. Compatibility and evidence policy

Each capability has a status:

| Status | Meaning |
|---|---|
| `Verified` | Captured and tested against real 4D Server version |
| `FixtureVerified` | Automated fixture tests pass, but not rechecked on all target versions |
| `Provisional` | Documentation/study basis; live test required |
| `Experimental` | Candidate behavior, not stable |
| `Unsupported` | Not implemented/intentionally unsupported |

Ledger fields: server version/build, REST/QMobile profile, endpoint/method, request headers/body, response status/headers/body, auth state, expected behavior, result and deviations.

The supplied preliminary C# prototype reportedly compiles and passes fake-handler smoke tests, but has not been tested against a real server or device. Preserve that qualification.

### 15.1 Stable-release verification checklist

On a real supported server verify:
1. REST root and URI resolution.
2. Directory login headers/body.
3. `authentify()` envelope and success interpretation.
4. `WASID4D` capture/reuse/rotation.
5. Expiry response and recovery.
6. `$catalog`, `$catalog/$all`, dataclass catalog.
7. Filter and `$params` escaping.
8. `@` wildcard vs exact equality.
9. `__ENTITIES`, `__COUNT`, `__FIRST`.
10. Entity get/create/update/delete.
11. `__KEY`/`__STAMP` conflict.
12. Entity-set creation/page/timeout/release.
13. Deferred relation/media.
14. Upload.
15. Function invocation envelope.
16. Date/time including empty values.
17. Error payload/status mapping.
18. iOS/Android cookie behavior.
19. AOT/trimmed Release build.
20. Offline partition isolation and transactional recovery.

QMobile requires its own captured mobile authentication/action/context/sync traffic and compatibility matrix.

## 16. Testing

- **Unit:** URI normalization/escaping, query serialization, cookie isolation, login single-flight, context snapshots/scopes, unknown-field serialization, date/time converters, error mapping, retry eligibility, partition keys, outbox transitions, sync transactions/cursors, deterministic codegen.
- **Protocol:** recorded fixtures and fake handlers assert exact method/path/query/headers/cookies/body/response/error. Include real captures and malformed/edge fixtures.
- **Integration:** disposable 4D project with dataclasses/relations, DataStore, exposed functions, auth function, media, concurrency conflict and optional mobile project/actions.
- **MAUI:** iOS/Android secure storage, native cookie behavior, resume/connectivity, pickers, authenticated media, WebView restrictions and trimmed Release.
- **Offline:** airplane mode during enqueue, termination during send, reconnect/retry, validation rejection/edit/retry, stamp conflict, identity switch, schema migration, attachment dependencies and duplicate delivery without idempotency.

## 17. Implementation roadmap

### M0 — Foundation
Solution/packages, target frameworks, build/analyzers/CI, compatibility ledger, fixture format, fake transport and reference-server plan. **Exit:** clean build, tests without MAUI workload, Core has no MAUI dependency.

### M1 — REST core
URI builder, transport, cookie lifecycle, directory login and configurable `authentify()`, catalog, dynamic queries, CRUD, errors and raw escape hatch. **Exit:** fixture coverage and real-server smoke test; cookie reuse demonstrated.

### M2 — ORDA and context
Query expansion, selections/paging, verified entity sets, relations/deferred values, functions/singletons, media, context scopes/events and profile isolation. **Exit:** verified contracts and concurrency/context tests.

### M3 — MAUI
DI, secure storage, device/app metadata, connectivity/lifecycle, Shell context, pickers and authenticated image helper. **Exit:** iOS/Android sample; restore/logout tested on devices.

### M4 — Offline
SQLite, partitions/migrations, cache, sync definitions, snapshots, outbox, rejected-task editing and conflicts. **Exit:** offline/reconnect tests and no cross-user leakage.

### M5 — Codegen/controls
Source generator, CLI, typed models/functions/store, AOT metadata, optional controls/templates/sample. **Exit:** deterministic generation and running generated sample.

### M6 — QMobile
Only after capture: mobile auth, action metadata/invocation, context header, `dataSynchro`/close, WebView bridge and verified delta sync. **Exit:** real-runtime fixtures and compatibility matrix; no unsupported behavior marketed as stable.

## 18. Reference MAUI app acceptance criteria

The sample must demonstrate: named profile; selected sign-in; secure session restore; catalog inspection; filtered/paged list; detail/relation navigation with context; create/edit/delete; authenticated deferred media; exposed function; concurrency conflict; offline cached read; queued offline operation; reconnect/sync; rejected-task edit/retry; identity/profile switch without cache leakage; sign-out retention policy; and, when QMobile is enabled, verified action/form/Open URL context/sync.

A sample that only fetches catalog and lists records is an M1 demo, not full SDK completion.

## 19. Open decisions

Resolve explicitly:
1. Supported TFMs based on release date and MAUI support matrix.
2. Whether directory login, `authentify()` or both are required in v1.
3. Actual expiry behavior per 4D version.
4. Entity-set URI creation/continuation/release.
5. Generic upload vs raw image contract.
6. Function path/method/argument/result envelopes.
7. Date/time, empty values and timezone behavior.
8. QMobile wire protocol from official runtime captures.
9. `__GlobalStamp`/`__DeletedRecords` validity or server-function alternative.
10. SQLite encryption provider/licensing.
11. Session ownership and multi-account DI model.
12. NuGet IDs and independent vs lockstep package versioning.

## 20. Study synthesis and recommendation

The five supplied studies contribute complementary strengths:
- **Claude prototype:** concrete C# transport/session implementation, cookie reuse, single-flight login, error inspection, query serialization, paging, partial updates, conflicts and media. Its documentation is candid about unverified and omitted features.
- **Gemini:** practical response-envelope mapping and incremental path from transport/auth/catalog to CRUD, functions, offline and MAUI.
- **GPT:** .NET package separation, DI-first experience, typed/dynamic coexistence, source generation and testable architecture.
- **Grok:** concise REST/ORDA surface, cookie/session emphasis, async paging and alignment with the pure-Dart `four_d` architecture.
- **Meta:** broad product scope, REST/QMobile distinction, context, mobile actions, offline modes, snapshots/outbox, compatibility risk policy and sample acceptance criteria.

**Consolidated recommendation:** use GPT/Meta package architecture as product structure; Claude's C# prototype as the first REST vertical-slice reference; Gemini/Grok endpoint mapping as the initial checklist; and Meta's context/offline/action model as the expansion target.

Do not promote the prototype unchanged into a stable NuGet package. Its fake-handler smoke tests are not real-server/device validation. In particular, `__GlobalStamp`/`__DeletedRecords`, upload assumptions, entity-set paths and session-expiry retry behavior remain provisional.

Prioritize a small, reliable, real-server-verified REST core. Then add MAUI platform services, offline support and typed code generation. Implement QMobile parity as a separately verified capability, not an undocumented extension of REST.

**Governing rule:** every public feature maps to a documented or captured 4D contract, has a compatibility status and automated tests. Where a contract is unknown, expose an extension point or raw request API rather than inventing behavior.
