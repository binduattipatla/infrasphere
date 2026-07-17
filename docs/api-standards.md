# API standards

The conventions every InfraSphere endpoint follows. [`api.md`](api.md) lists what the
endpoints are; this says how all of them behave, so a new module's API is predictable
before it is documented.

The integration suite in `tests/InfraSphere.IntegrationTests/ErrorContractTests.cs` asserts
what is written here. If the two disagree, one of them is a bug.

---

## 1. Shape

- Base path `/api/v1`. The version changes only for a breaking change.
- JSON in, JSON out. Property names are `camelCase`.
- Enums are strings: `"status": "Suspended"`, never `2`.
- Timestamps are UTC, ISO 8601, and the property name ends in `Utc`:
  `"createdAtUtc": "2026-09-14T10:30:00Z"`. Calendar dates with no time are `"2026-09-14"`.
- Identifiers are GUIDs.
- A property whose value is null is left out of the response.
- Collections are replaced, not patched. `PUT /users/{id}/roles` takes the user's complete
  role set; send `[]` to mean none. Leaving the field out is a validation error, not
  "none".

---

## 2. Success

**The resource is the body.** There is no `{ "success": true, "data": … }` envelope: the
HTTP status already says whether it worked, and a wrapper is one more thing for every
client to unwrap.

| Outcome | Status | Body |
|---|---|---|
| Read, or an update that returns the resource | `200` | The resource |
| Created | `201` | The resource, with a `Location` header pointing at it |
| Done, nothing to return | `204` | Empty |

### Lists

A list that can grow is paged, and comes back in this shape:

```json
{
  "items": [ … ],
  "totalCount": 137,
  "page": 2,
  "pageSize": 25,
  "totalPages": 6,
  "hasPrevious": true,
  "hasNext": true
}
```

| Parameter | Default | Rule |
|---|---|---|
| `page` | `1` | 1 or more |
| `pageSize` | `25` | 1 to 200 |
| `sortBy` | endpoint-specific | One of a documented list. Anything else is a `400` |
| `sortDescending` | `false` | |

An unrecognised `sortBy` is refused instead of falling back to a default. A page that is
silently sorted some other way looks correct and is not.

A list that is small and bounded by design, such as roles, is returned as a plain array.

---

## 3. Errors

Every failure is an [RFC 7807](https://www.rfc-editor.org/rfc/rfc7807) problem document
with content type `application/problem+json`:

```json
{
  "status": 400,
  "title": "The request could not be processed.",
  "detail": "The password does not meet the password policy.",
  "instance": "/api/v1/auth/register",
  "code": "validation.password_policy",
  "traceId": "c0ffee1234567890abcdef1234567890",
  "errors": {
    "password": ["Password must be at least 12 characters long."]
  }
}
```

| Field | |
|---|---|
| `status` | The HTTP status, repeated |
| `title` | The same for every error with that status |
| `detail` | A sentence for a person. **May be reworded at any time. Never parse it** |
| `instance` | The request path |
| `code` | Stable and machine-readable. **This is what a client branches on** |
| `traceId` | Identifies the request in the logs. See §5 |
| `errors` | Present only when the failure belongs to particular fields |

This holds for *every* failure, including the ones the framework raises before any
application code runs: a missing token, an unknown route, the wrong HTTP method. A client
needs exactly one error handler.

### Status codes

| Status | Meaning | Typical codes |
|---|---|---|
| `400` | The request is wrong and retrying it unchanged will not help | `validation.*`, `request.bad_request` |
| `401` | No valid session. Sign in, or refresh | `auth.unauthenticated`, `auth.invalid_credentials` |
| `403` | Signed in, but not allowed | `auth.forbidden`, `user.cannot_modify_self` |
| `404` | The resource, or the route, does not exist | `user.not_found`, `request.not_found` |
| `405` | Wrong method for this route | `request.method_not_allowed` |
| `409` | Valid, but conflicts with the current state | `validation.email_already_in_use`, `role.in_use`, `conflict.*` |
| `413` | Body too large | `request.payload_too_large` |
| `415` | Body is not JSON | `request.unsupported_media_type` |
| `500` | A fault. The response says nothing beyond the trace id | `server.unexpected_error` |
| `503` | A dependency is down | `dependency.database_unavailable` |
| `504` | A dependency did not answer in time | `dependency.timeout` |

`401` versus `403`: a `401` means "I do not know who you are"; a `403` means "I know, and
the answer is no". A client retries a `401` after refreshing its token. It never retries a
`403`.

### Error codes

`<area>.<what_went_wrong>`, lowercase with underscores. The full list is
`Application/Common/ErrorCodes.cs`, mirrored for the frontend in
`frontend/src/api/errors.ts`. Codes are a published contract: add new ones, never rename.

| Prefix | Raised by |
|---|---|
| `auth.` | Authentication and session state |
| `validation.` | The request's content |
| `user.` `role.` `site.` `asset.` | A rule about that resource |
| `request.` | The HTTP pipeline, before a controller ran |
| `conflict.` | The database refusing something a service did not catch |
| `dependency.` `server.` | Faults |

### What a fault does not say

A `500` carries the trace id and nothing else. No exception type, no message, no stack
trace, no SQL. All of that goes to the log, where the trace id finds it. In Development
only, `detail` holds the full exception, because that is where it is being read.

---

## 4. Validation

Two layers, in order.

**Shape**, checked before the request reaches a service: required fields, lengths,
formats, ranges, allowed values. Declared as attributes on the request DTOs. A failure is:

```json
{
  "status": 400,
  "code": "validation.invalid_request",
  "detail": "One or more fields are invalid.",
  "errors": {
    "email": ["The Email field is not a valid e-mail address."],
    "confirmPassword": ["The passwords do not match."]
  }
}
```

**Rules**, checked by the service, for anything that needs data or configuration to
decide: is this address taken, does this password meet the estate's policy, does this role
exist. These carry a specific code — `validation.email_already_in_use` — and `errors` only
when the failure is about a field.

### Field error keys

`errors` is keyed by **the property name as the client sent it**: `camelCase`, with a
dotted path for nested values (`address.postalCode`) and an index for list items
(`roles[2]`). A failure that belongs to the body as a whole — malformed JSON, an empty
body — is keyed `body`.

Every broken rule is reported at once. A form should not need three round trips to learn
three things are wrong with it.

### What is always validated

- Every string has a maximum length. An unbounded string is a denial-of-service waiting
  for someone to notice.
- Every list has a maximum item count, and each item a maximum length.
- An enum value must be a defined member, sent as its name.
- A field that replaces a set is required. Omitting it is an error; `[]` is an instruction.

---

## 5. Correlation and logging

Every request has one id.

- Send `X-Correlation-ID` to supply your own, or leave it out and one is generated.
- The response always carries it back in `X-Correlation-ID`.
- It is the `traceId` in an error body.
- It is the `CorrelationId` property on every log line the request produced.

So a user quoting the trace id from an error message, or a developer reading the header in
the browser's network tab, has what is needed to find the request in the logs with one
search.

A supplied id must be 64 characters or fewer and contain only letters, digits, `-`, `_`
and `.`. Anything else is replaced with a generated one, not repeated: the value is
written to the log and echoed in a header, so it is not a place to accept arbitrary text.

### What is logged

One summary line per request: method, path, status, duration, user id, client address,
user agent. Faults log the exception. Health probes are logged only at verbose level.

| Outcome | Level |
|---|---|
| `2xx`, `3xx` | Information |
| `4xx` | Warning |
| `5xx`, or an unhandled exception | Error |

### What is never logged

Request bodies, query strings, and header values other than the user agent. Requests to
this API carry passwords and tokens.

### Where it goes

| Sink | Format | Notes |
|---|---|---|
| Console | Text, with the correlation id | For a developer, and for a container platform that collects stdout |
| `logs/infrasphere-<date>.log` | Compact JSON, one event per line | Rolls daily and at 50MB; 14 files kept. For shipping to a log store |

Both are configured under `Serilog` in `appsettings.json`.

---

## 6. Authorization

- An endpoint names the **permission** it needs: `[RequiresPermission(Permissions.Assets.Read)]`.
  Never a role.
- An endpoint that needs a session but no particular permission uses `[Authorize]`.
- An endpoint that needs neither says so with `[AllowAnonymous]`, on the action.
  **Never on the controller**: there it overrides `[Authorize]` on every action beneath it.

---

## 7. Adding an endpoint

1. Request and response types go in `Application/DTOs`, with validation attributes on the
   request.
2. The service returns `Result` or `Result<T>`. It does not throw for an expected failure.
3. The controller derives from `ApiControllerBase` and returns `ToActionResult(result)`, or
   `ToCreatedResult` for a `201`. It contains no logic of its own.
4. New failure? Add the code to `ErrorCodes.cs` and `frontend/src/api/errors.ts`.
5. Add an integration test. For a new *kind* of failure, add it to `ErrorContractTests`.
