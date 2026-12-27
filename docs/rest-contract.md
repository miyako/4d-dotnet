# REST contract notes

The SDK targets the 4D Server REST/ORDA surface under `/rest/`. Core request/response shapes
were captured from a local 4D Server 21.2 and are stored under `contracts/rest/*.verified.json`;
evidence is tracked in [compatibility/ledger.md](compatibility/ledger.md).

## Paths

- Catalog: `$catalog/$all`, `$catalog/{dataClass}`
- Directory login: `$directory/login` (verified; headers `4D-USERNAME` / `4D-PASSWORD`)
- Data classes: `{dataClass}`, `{dataClass}({key})`. A slash path like `{dataClass}/{key}` is
  treated as an attribute and returns HTTP 404 on 21.2.
- Query options: `$filter`, `$params`, `$orderby`, `$skip`, `$top`, `$limit`, `$attributes`,
  `$expand`, `$distinct`, `$compute`, `$asArray`, `$queryPlan`, `$queryPath`
- Upload: `$upload` (provisional)
- Exposed datastore functions: `{function}` with a JSON array of arguments (provisional)
- Exposed data class functions: `{dataClass}/{function}` with a JSON array body (verified)
- Exposed entity functions: `{dataClass}({key})/{function}` with a JSON array body (verified)
- Updates: `PUT {dataClass}({key})` with `__KEY` and `__STAMP` in the JSON body (verified).
  On 21.2 `PATCH` returns the entity unchanged, and `PUT` without `__KEY` creates a new row.

The base URI receives `/rest/` automatically when it does not already end with it.

## Query parameter safety

Filter text and values are separate: values go into a JSON `$params` array. Absolute media URLs
must be same-origin unless `AllowCrossOriginMedia` is enabled. Cross-origin redirects are not
followed automatically.

## Envelopes

Response parsing understands `__entity`, `__entities`, `__ENTITIES`, `__COUNT`, `__FIRST`,
`__STATUS`, `__KEY`, `__STAMP`, `__deferred` and `__entityset`. When `__STATUS.status` is
`>= 400`, the call throws the mapped exception even with HTTP 200.

## Verified against 4D Server 21.2

The local project in `tests/FourDTestServer` captured catalog, login/session, query, create,
update, delete, data class function and entity function shapes. A successful update returns the
entity, and conflict errors can arrive as HTTP 200 with `__STATUS.success=false`. Data class
functions return `{"result":...}`; entity functions wrap the same field with `__THIS`.

Still provisional: entity-set create/page/release, lock/unlock, upload, stamp-based deletion,
role/database password configuration and all QMobile paths.
