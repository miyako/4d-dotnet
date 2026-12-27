# QMobile profile

QMobile support is intentionally gated. `FourDQMobileCapabilityRegistry.Default` marks every
operation `Unsupported` (or `Provisional` only when a fixture is explicitly registered), and
`EnsureAvailable` throws `FourDProtocolException` for unavailable capabilities.

What exists now:

- A capability registry with a default ledger (`FourDCapabilities.Default`).
- The `X-QMobile-Context` header encoder/decoder for navigation context.
- A seam to register a capability with a fixture path once capture is verified.

What is deliberately absent:

- QMobile guest/email sign-in.
- QMobile-specific data, action, media and sync endpoints.
- Any assumption about QMobile request/response shapes.

Add a fixture under `contracts/qmobile/`, verify it against a real server, then register the
capability with the fixture path before exposing an operation. Until then, callers should use the
REST profile API directly.
