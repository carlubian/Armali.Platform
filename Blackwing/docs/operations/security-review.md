# Security Review (Phase 6)

Review of Blackwing v1 before the production deployment, 2026-12-06. Scope:
authentication and authorization of every endpoint, collection isolation,
cross-site request forgery, upload hardening, delivery, the ingress, and the
operational tooling. Findings fixed in Phase 6 are marked **Fixed**.

## Endpoint Authorization And Isolation

Checked by `tests/backend/Blackwing.IntegrationTests/Security/EndpointSecurityTests.cs`,
which enumerates the endpoints the host actually maps (so a new endpoint is
covered automatically or fails the test):

- **Authentication**: every `/api/*` endpoint except sign-in and its antiforgery
  token answers `401` without a session.
- **Antiforgery**: every state-changing endpoint (POST/PUT/PATCH/DELETE,
  including sign-in, sign-out, and uploads) answers `400 request.antiforgery`
  without the `X-CSRF-TOKEN` header. Cookies are `HttpOnly`; the token is bound
  to the signed-in identity.
- **Ownership**: a second account gets `404` (never `403`, so no existence
  leak) for every image and tag id route of another account: delivery
  (thumb/preview/original), detail, position, validate, reject, restore, tag
  replacement, delete, tag rename, merge (as source and as target), deletion
  preview, delete, and star/unstar. It cannot put another account's tag on its
  own image. Collection reads (status, queue, failed, summary, gallery with a
  foreign tag filter, gallery summary and facets, tag list and search,
  launcher) show only its own data, and "discard all failed" leaves the other
  account's failed images alone. The test then checks in the database that the
  victim's images, tags, links, and stars are unchanged, and that every image,
  tag, and launcher endpoint took part.
- **Database guarantee**: `image_tags` carries `owner_id` in both composite
  foreign keys, so a cross-collection link is impossible even with a service
  bug.
- **Admin**: account management requires the `Admin` role; administrators have
  no route into another account's images (requirement 2: admins cannot see
  others' images).

## Sign-In Rate Limiting — Fixed

The sign-in limiter (10 attempts per minute per client address) partitioned by
the connection's remote address. Behind the frontend's Caddy every request
comes from the proxy, so the limit was shared by the whole household: ten
mistyped passwords locked everybody out for a minute. The backend now applies
`X-Forwarded-For` / `X-Forwarded-Proto` from the last hop
(`ForwardedHeadersExtensions`): Caddy replaces any value a browser sends, and
the backend is reachable only through Caddy on the internal network. Covered
by `Sign_in_attempts_are_limited_per_client_behind_the_proxy`. Identity
lockout still protects each account.

## Security Headers — Fixed

Caddy sent no security headers. It now adds, on every response:
`Content-Security-Policy` (`default-src 'self'`, scripts only from the origin,
`frame-ancestors 'none'`, no objects, styles allow inline attributes),
`X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`,
`Referrer-Policy: same-origin`, and drops the `Server` header. The smoke test
checks the headers; the full-flow Playwright test fails on any CSP violation.

## Upload Hardening

Reviewed, no change needed:

- One file per request, raw body streamed to `staging/` while hashing; the
  50 MB limit is enforced while streaming (`413`, nothing kept). Kestrel's body
  limit is lifted only on the upload endpoint; Caddy does not buffer bodies.
- The format comes from the magic bytes (JPEG/PNG/WebP), never the name or
  the declared content type (`415` otherwise). The upload route only matches
  `application/octet-stream` and image content types.
- The `X-File-Name` header is percent-decoded, reduced to its last path
  segment, stripped of control characters, and shortened to 255 characters; it
  is only ever used as display text and as the download name (RFC 5987
  encoded). Storage paths are built from the server-generated id, owner id,
  and a validated extension (`ImageFileKey`), so no request value reaches a
  file path.
- Decoding is done by libvips with a 100-megapixel limit checked from the
  header before any pixel is decoded; undecodable files fail permanently.
  Keep `NetVips` and `NetVips.Native.*` current: libvips parses untrusted
  files.
- Derivatives are re-encoded WebP with all metadata stripped (no GPS or camera
  data). Originals are served byte-for-byte as attachments with the detected
  content type and `nosniff`.
- The batch limit (200) is a browser convenience; the server has no batch
  concept, and each request is authenticated, rate-free but bounded by size.

## Delivery

Owner-only, `Pending`/`Validated` only, `Cache-Control: private` (derivatives
immutable, originals revalidated so a deleted image is not served from cache),
ETags from id + variant, range requests only for originals, files streamed.

## Operations

- Backups contain every collection: `BLACKWING_DATA_PATH/backups` must stay as
  protected as the data itself (UID 5526, no wider permissions), and the
  household service must encrypt it off-server.
- `pg_dump` receives the password through `PGPASSWORD`, never on the command
  line; its error output is only logged.
- The maintenance commands run inside the backend container with its
  configuration; they are not exposed over HTTP.
- The bootstrap administrator's defaults are development values; the
  deployment runbook requires overriding them and changing the password after
  the first sign-in.

## Accepted Risks

- Plain HTTP on the household network (TLS out of scope, as in Segaris).
- No content scanning beyond decoding: files are images only to the extent
  libvips accepts them, and originals are only ever downloaded, never rendered
  from their original bytes by the app.
