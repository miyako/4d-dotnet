# FourD test server project

Disposable 4D Server project used by the SDK's local integration tests. It defines the
`Customer` and `Order` dataclasses, sample rows, and exposed DataClass/Entity functions.
`settings.4DSettings` enables the web server and REST at port 18081 when the project opens.
The `Startup` method seeds two customers and one order on first launch.

Launch with the installed 4D Server 21.2 bundle (the 21.3 installs on this machine have no
Server app):

```sh
export FOURD_TEST_SERVER='/Applications/4D 21.2/4D Server.app/Contents/MacOS/4D Server'
"$FOURD_TEST_SERVER" --headless \
  --project="$PWD/tests/FourDTestServer/Project/FourDTestServer.4DProject" \
  --data="$PWD/tests/FourDTestServer/Data/FourDTestServer.4dd" \
  --startup-method=Startup
```

REST base: `http://127.0.0.1:18081/rest/`. The settings listen on all interfaces, so restrict
this machine's firewall or stop the server when not testing; this project must not be exposed
beyond the local machine.

The default 4D directory account is used by tests (`Administrator`, empty password). That is
safe only because this is a disposable local project with no directory password configured.

Run the opt-in SDK integration test while the server is running:

```sh
FOURD_LIVE_REST_URI='http://127.0.0.1:18081/rest/' \
  dotnet test tests/FourD.Core.Tests/FourD.Core.Tests.csproj \
  --filter FullyQualifiedName~LiveServerTests
```

The test signs in, reads the catalog, queries `Customer`, exercises an expanded relation,
creates/updates/deletes a throwaway row, and calls both function scopes. Without
`FOURD_LIVE_REST_URI` the test returns without touching a server.

Verified 21.2 behaviors:

- Session cookie is `4DSID_FourDTestServer` (not `WASID4D`).
- Entity URLs are `Customer(1)`; `Customer/1` returns 404.
- Updates use `PUT` with `__KEY` and `__STAMP` in the body. `PATCH` is silently ignored and a
  `PUT` without `__KEY` creates another row.
- A failed optimistic update can be HTTP 200 with `__STATUS.success=false`.
- DataClass functions are `POST Customer/echoText`; entity functions are
  `POST Customer(1)/addPoints`; both take a JSON array and return a `result` member.
- Date-only storage values are serialized as `27!12!2026`.
