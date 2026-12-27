# Migrating from 4D 1.0-era code

The old prototype (`FourD.Rest`) is not available in this repository, so this guide describes
the conceptual mapping to the new public API rather than a line-by-line port.

| Old idea | New API |
| --- | --- |
| Ad-hoc `HttpClient` wrapper | `FourDProfile` + `FourDClient`; transport is injectable for tests |
| Manual cookie handling | `FourDSessionManager` inside the client |
| String-concatenated filters | `FourDQuery.Filter` + `Parameters` (`$params` JSON) |
| Untyped `JsonElement` everywhere | `FourDDataClass` dynamic API and `FourDTypedQuery<T>` |
| Hand-written models | Catalog + `FourD.CodeGen` source generator |
| Local shadow database | `FourD.Offline` partitioned SQLite store with snapshot/outbox |
| Implicit last-write-wins | Explicit conflict state and resolver callback |

Suggested migration steps:

1. Move environment/server configuration into profiles; remove credentials from code.
2. Replace manual cookie code with `SignInAsync`; set `Session.Persistence = Secure`.
3. Convert filter string interpolation to parameter placeholders and `Parameters(...)`.
4. Fetch the catalog and generate typed models/`AppDataStore`.
5. Replace ad-hoc offline queues with the outbox, and add a conflict-resolution policy chosen by
   the application (never silent last-write-wins).

Behavioral differences to expect:

- Non-idempotent requests are never retried, including after 401.
- Cross-origin downloads are refused unless explicitly enabled.
- Sync filter parameters must come from `userInfo` or fixed definition values.
- QMobile features throw until fixtures are registered.
