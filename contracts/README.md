# Contracts and fixtures

These files describe target request/response shapes. Files ending in `.verified.json` were
captured from the local 4D Server 21.2 project in `tests/FourDTestServer`; other REST files are
provisional assumptions used by fake-transport tests.

- `rest/` — documented/provisional REST request and response examples
- `qmobile/` — QMobile capability ledger; all gated operations are unsupported
- `schemas/` — JSON Schemas for fixture and ledger validation
- `fixtures/` — captures produced by `eng/scripts/fourd-compat-capture.sh`
