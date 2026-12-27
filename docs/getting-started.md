# Getting started

## 1. Add packages

For a console or service, add `FourD.Core`. For MAUI add `FourD.Maui` (and optionally
`FourD.Offline`, `FourD.Maui.Controls`). The packages are not published yet; use project
references or `dotnet pack` a local feed.

## 2. Configure a profile

```csharp
var profile = new FourDProfileBuilder()
    .ServerUri(new Uri("https://myserver.example/rest/"))
    .Authentication(FourDAuthentication.Directory())
    .Build() with { Name = "production" };
```

`ServerUri` must be HTTPS unless `AllowInsecureHttp(true)` is set explicitly on a development
profile. Credentials are never part of the profile.

## 3. Sign in

```csharp
var result = await client.SignInAsync(FourDCredentials.FromDirectory(user, password));
if (result.State != FourDAuthenticationState.Authenticated)
    throw new InvalidOperationException(result.StatusText);
```

Concurrent sign-in calls are single-flight. On 4D Server 21.2 the client accepts the
`4DSID_<database>` session cookie (and the legacy `WASID4D` name), rotates it on every successful
response, and retries one safe (idempotent) request after a 401 by re-authenticating once.

## 4. Query dynamically

```csharp
var page = await client.DataClass("Customer")
    .Query()
    .Filter("country = :1 AND revenue > :2")
    .Parameters("FR", 1000)
    .OrderBy("name")
    .Skip(0).Top(50)
    .ExecuteAsync();
```

Filter values are always passed through `$params`, never interpolated into the filter.

## 5. Query with typed models

Run the catalog-driven generator:

```bash
fourd catalog fetch --profile development --output catalog.json
fourd codegen --catalog catalog.json --namespace MyApp.Models --output Generated
```

Or add a `catalog.json` (or `*.fourdcatalog.json`) as an `AdditionalFiles` item and reference
`FourD.CodeGen` with `OutputItemType="Analyzer"`. Set `FourDNamespace` in the project (and add
`<CompilerVisibleProperty Include="FourDNamespace" />`) to choose the namespace.

Then:

```csharp
var store = new AppDataStore(client);
var typed = await store.Customer.Query().OrderBy("name").Top(10).ExecuteAsync();
```

## 6. Offline

```csharp
var sync = new FourDSyncOptions()
    .Define("Customer", d => d
        .Filter("salesRep = :1")
        .ParametersFromUserInfo("salesRep"));
var manager = await FourDOfflineBootstrap.CreateAsync(client, sync, rootDirectory, installationId);
```

See [offline-sync.md](offline-sync.md).

## Errors

`FourDValidationException`, `FourDNotFoundException`, `FourDPermissionException`,
`FourDConflictException`, `FourDAuthenticationException`, `FourDProtocolException` and
`FourDServerException` map HTTP and `__STATUS` failures. Each carries the correlation ID and
the operation path where available.
