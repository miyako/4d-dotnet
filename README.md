# FourD .NET SDK

An importable .NET SDK for 4D Server REST/ORDA. It provides a transport-safe client, session and
cookie handling, catalog-driven typed code generation, offline snapshots with a durable outbox,
and optional MAUI integration. Business rules and permissions remain on 4D Server.

## Packages

| Package | Purpose |
| --- | --- |
| `FourD.Core` | REST/ORDA client, sessions, context, catalog, dynamic and typed queries, functions, media, diagnostics |
| `FourD.Maui` | Platform seams, DI factory, secure storage adapter, lifecycle/connectivity helpers, WebView bridge |
| `FourD.Offline` | Partitioned SQLite cache, snapshots, filtered sync definitions, durable outbox, conflict handling |
| `FourD.CodeGen` | Roslyn source generator and catalog-to-C# emitter (shared with the CLI) |
| `FourD.CodeGen.Tool` | `fourd` CLI: catalog fetch/diff and code generation |
| `FourD.Maui.Controls` | Platform-neutral login, action form and sync view models |
| `FourD.Templates` | `dotnet new fourd-maui` and `dotnet new fourd-console` |

All packages target `net8.0` and `net10.0` except the code generator (Roslyn analyzer,
`netstandard2.0`) and the CLI (`net8.0`).

## Quick start

```csharp
using FourD.Core;

var profile = new FourDProfileBuilder()
    .ServerUri(new Uri("https://myserver.example/rest/"))
    .Authentication(FourDAuthentication.Directory())
    .Build() with { Name = "production" };

await using var client = new FourDClient(profile);
var login = await client.SignInAsync(
    FourDCredentials.FromDirectory("alice", Environment.GetEnvironmentVariable("FOURD_PASSWORD")!));

var page = await client.DataClass("Customer")
    .Query().Filter("country = :1").Parameters("FR").Top(20).ExecuteAsync();
```

See [docs/getting-started.md](docs/getting-started.md).

## Compatibility

Every documented feature carries a compatibility status. Directory authentication, the
`__STATUS` envelope, entity-set paths, CRUD stamp handling, exposed functions, upload and
date formats currently have **provisional** contract status: they are implemented from the
documented 4D REST surface and validated with local fake-transport fixtures, but have not been
verified against a licensed 4D Server in this repository. QMobile operations are **Unsupported**
until captured fixtures are registered.

Do not treat tests using the fake transport as server verification. See
[docs/compatibility/ledger.md](docs/compatibility/ledger.md) and
[docs/compatibility/support-matrix.md](docs/compatibility/support-matrix.md).

## Repository layout

- `src/` packages
- `tests/` xUnit tests (fake transport; no server required)
- `samples/` runnable/inspectable samples
- `docs/` guides and compatibility artifacts
- `contracts/` captured/target fixture shapes and JSON schemas
- `eng/` build, test, packaging, contract and smoke scripts

## Build

```bash
export PATH="$HOME/.dotnet:$PATH"
dotnet build FourD.slnx
dotnet test FourD.slnx
```

MAUI application heads need the MAUI workload; the SDK's `FourD.Maui` package itself is
platform-seam based and builds without it.
