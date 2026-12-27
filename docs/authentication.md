# Authentication and sessions

## Strategies

- **Directory** (`FourDAuthentication.Directory()`): `POST $directory/login` with
  `4D-USERNAME` and `4D-PASSWORD` headers. Verified on 4D Server 21.2: the response is
  `{"result":true}` and the session arrives in `Set-Cookie`. The request must send a body
  (an empty body with `Content-Length: 0` is enough) or 4D answers HTTP 411.
- **Authentify** (`FourDAuthentication.Authentify(path)`): an exposed function whose response is
  accepted as an authentication result. **Provisional**.
- **Custom**: caller-supplied headers or an endpoint; the SDK does not guess server semantics.
- **QMobile guest/email**: not available. The SDK throws a protocol exception because no
  captured QMobile authentication fixture is registered.

## Sessions

On 4D Server 21.2 the REST session cookie is `4DSID_<database>`. The SDK auto-detects that
name from `Set-Cookie` (older documentation used `WASID4D`; a custom `Session.CookieName` is
honored exactly). The cookie is parsed from `Set-Cookie`, rotated on successful responses, and
included as `Cookie` only on same-origin requests. It is never logged; diagnostics
redact `Authorization`, `Cookie`, `Set-Cookie`, `4D-PASSWORD`, `4D-USERNAME` and `X-4D-Session`.

Persistence is off by default (`Memory`). Set `Session.Persistence = Secure` and supply an
`IFourDSecureStore`. The SDK stores the serialized session, not the password; the MAUI adapter
uses platform SecureStorage. Sign-out removes the stored session even if server logout fails.

## Retry rules

- Only idempotent requests are retried, and only for 408, 429 or 5xx.
- A 401 retries at most once after a single-flight re-authentication; uploads and other
  non-idempotent calls are never retried.
- Expiry-based local validation is a heuristic and is marked provisional.

## Verification state

Responses in `PendingVerification` state expose the raw `VerificationData` and
`RequiredVerifications`. The SDK does not invent verification endpoints; callers submit through
an exposed function configured by the application.
