# Compatibility ledger

Status meanings:

- **Verified** — captured against a licensed 4D Server and covered by a contract fixture in
  `contracts/`.
- **Provisional** — implemented from public documentation and local fake-transport tests; not
  verified against a server.
- **Unsupported** — not implemented or gated until a fixture exists.

## REST surface

| Feature | Status | Evidence | Notes |
| --- | --- | --- | --- |
| `/rest/` base and URL escaping | Verified | `contracts/rest/*.verified.json` | 4D 21.2; same-origin guards are SDK policy |
| `$catalog/$all` parsing | Verified | `contracts/rest/catalog.verified.json` | `properties.supportJSONEntityKey`, `dataClasses[].uri` captured |
| `$directory/login` with `4D-USERNAME`/`4D-PASSWORD` | Verified | `contracts/rest/login.verified.json` | Response `{"result":true}`; empty body requires `Content-Length: 0` |
| Authentify exposed function | Provisional | unit tests | Response mapping is permissive |
| `4DSID_<database>` / `WASID4D` session cookie | Verified | `contracts/rest/login.verified.json` | 21.2 sends `4DSID_<database>`; legacy name still accepted |
| 401 single-flight re-auth on idempotent calls | Provisional | fake-transport tests | Only one retry |
| `$filter/$params/$orderby/$skip/$top` | Verified (basic) | `contracts/rest/query.verified.json` | `$filter/$params` combination still needs a capture |
| Entity query envelope `__ENTITIES` | Verified | `contracts/rest/query.verified.json` | Query response uses uppercase `__ENTITIES`; code accepts both cases |
| CRUD create/update/delete with key/stamp | Verified | `contracts/rest/crud.verified.json` | 21.2 uses PUT with body `__KEY`/`__STAMP`; PATCH is ignored; update conflicts are HTTP 200 with `__STATUS.success=false` |
| Lock/unlock | Provisional | documented paths | Not tested against server |
| Entity-set create/page/release | Provisional | documented paths | Endpoints and body shape need capture |
| Exposed data class function | Verified | `contracts/rest/function.verified.json` | POST with JSON array; result envelope `{"result":...}` |
| Exposed entity function | Verified | `contracts/rest/function.verified.json` | Path `{dataClass}({key})/{function}`; result includes `__THIS` and `result` |
| Datastore function | Provisional | fake-transport tests | Only via concrete `FourDClient` |
| Singletons | Provisional | documented paths | Read + function only |
| Upload multipart | Provisional | fake-transport tests | `$upload` path needs capture |
| Same-origin authenticated download | Provisional | unit tests | Cross-origin opt-in exists |
| `__STATUS.status` / `success` error mapping | Verified (conflict) | `contracts/rest/crud.verified.json` | Update conflicts arrive as HTTP 200 with `__STATUS.success=false` |
| 4D date formats | Verified (date) | local 21.2 capture in server responses | Server emits `d!m!yyyy`; numeric `__STAMP`; ISO query timestamp |
| QMobile guest/email auth | Unsupported | ledger registry | Gated |
| QMobile context header | Provisional | round-trip test | Header encoding not server-verified |
| QMobile-specific operations | Unsupported | ledger registry | No fixtures |
| Offline partition isolation | Verified locally (SQLite) | tests | SDK behavior, independent of 4D |
| Outbox state machine | Verified locally | tests | At-least-once semantics |
| Snapshot creation/install | Provisional | implementation | Real snapshot requirements not validated |
| Code generation determinism | Verified locally | tests | No server dependency |
| MAUI device behavior | Unsupported | none | No workload/device available |

A fixture under `contracts/` is a target shape or a capture; the ledger must be updated when a
real capture replaces a fake-transport test.
