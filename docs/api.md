# InfraSphere API — Sprint 1 reference

Base path `/api/v1`. Swagger UI at `/swagger` in Development.

The conventions every endpoint follows — the error document, validation, paging,
correlation ids — are in [`api-standards.md`](api-standards.md). This page lists the
endpoints.

Every response is JSON. Every failure is an RFC 7807 problem document with two InfraSphere
extensions:

```json
{
  "status": 400,
  "title": "The request could not be processed.",
  "detail": "The password does not meet the password policy.",
  "instance": "/api/v1/auth/register",
  "code": "validation.password_policy",
  "traceId": "c0ffee1234567890abcdef1234567890",
  "errors": { "password": ["Password must be at least 12 characters long."] }
}
```

**Branch on `code`.** `detail` is prose written for humans and may be reworded at any time.

`errors` is keyed by the field name as you sent it, in camelCase. `traceId` is the same
value as the `X-Correlation-ID` response header; send that header yourself to supply your
own id.

Three codes can come back from any endpoint, raised before a controller runs:

| Code | Status | |
|---|---|---|
| `validation.invalid_request` | 400 | A field is missing, too long, or the wrong type. `errors` says which |
| `auth.unauthenticated` | 401 | No token, or one that is expired, revoked or not ours |
| `auth.forbidden` | 403 | Signed in, but without the permission the endpoint names |

---

## Authentication

Send the access token as `Authorization: Bearer <token>`. It lives 15 minutes; use
`/auth/refresh` to get another. The refresh token is single-use — it is rotated on every
exchange, so store what comes back and discard what you sent.

Presenting an already-rotated refresh token is treated as evidence the value leaked and
revokes **every** session for that user.

### `POST /auth/register` · anonymous

Creates an account. Unless `Auth:RequireEmailConfirmation` is on, the response includes a
signed-in session.

```jsonc
// request
{ "email": "dana.reyes@infrasphere.io", "password": "…", "confirmPassword": "…",
  "firstName": "Dana", "lastName": "Reyes", "phoneNumber": null, "jobTitle": "Technician" }

// 200
{ "userId": "…", "email": "dana.reyes@infrasphere.io",
  "requiresEmailConfirmation": false,
  "session": { "tokenType": "Bearer", "accessToken": "…", "accessTokenExpiresAtUtc": "…",
               "refreshToken": "…", "refreshTokenExpiresAtUtc": "…", "user": { … } },
  "message": "Your account is ready." }
```

New accounts get the `Requester` role: raise and track your own service requests, nothing
else.

| Code | Status | |
|---|---|---|
| `validation.email_already_in_use` | 409 | |
| `validation.password_policy` | 400 | `errors.password` lists every failed rule at once |
| `auth.self_registration_disabled` | 403 | `Auth:SelfRegistrationEnabled` is off |

### `POST /auth/login` · anonymous

```jsonc
// request
{ "email": "dana.reyes@infrasphere.io", "password": "…" }
// 200 → AuthResponse
```

| Code | Status | |
|---|---|---|
| `auth.invalid_credentials` | 401 | Returned for an unknown address, a wrong password **and** a locked-out account, with identical wording and comparable latency. |
| `auth.account_not_active` | 401 | Suspended or deactivated |
| `auth.email_not_confirmed` | 401 | |

Account state is checked *after* the password, so an anonymous caller cannot learn that an
address exists by being told it is suspended.

A locked-out account gets `auth.invalid_credentials` whatever password is sent, including
the right one. Reporting the lockout would confirm the address exists, and checking the
password during it would let an attacker keep guessing and learn when a guess was right.
The lockout ends on its own after `Auth:LockoutDuration`; resetting the password ends it
sooner.

### `POST /auth/refresh` · anonymous

```jsonc
{ "refreshToken": "…" }   // 200 → AuthResponse, with a new refresh token
```

| Code | Status | |
|---|---|---|
| `auth.invalid_refresh_token` | 401 | Never issued |
| `auth.refresh_token_expired` | 401 | |
| `auth.refresh_token_revoked` | 401 | **Reuse detected — every session for this user has been revoked** |
| `auth.account_not_active` | 401 | |

### `POST /auth/logout` · anonymous

`{ "refreshToken": "…" }` → `204`. Always `204`, even for an unknown token: the caller's
intent is satisfied either way, and reporting otherwise would let an anonymous caller probe
for valid token values.

### `POST /auth/logout-everywhere` · authenticated

`204`. Revokes every refresh token and rotates the security stamp, so access tokens already
issued stop being accepted.

### `POST /auth/forgot-password` · anonymous

```jsonc
{ "email": "dana.reyes@infrasphere.io" }

// 200 — the same body whether or not the address is registered
{ "message": "If an account exists for that address, a password reset link is on its way." }
```

Requesting a new link retires any outstanding one. The link is
`{Auth:FrontendBaseUrl}/reset-password?token=…` and lives 30 minutes.

### `POST /auth/reset-password` · anonymous

```jsonc
{ "token": "…", "newPassword": "…", "confirmPassword": "…" }
```

Consumes the token, rotates the security stamp and revokes every session. The user signs in
again with the new password.

| Code | Status | |
|---|---|---|
| `auth.invalid_reset_token` | 400 | Unknown, expired, already used, or superseded — all reported identically |
| `validation.password_policy` | 400 | |
| `validation.password_reused` | 400 | Same as the current password |

### `POST /auth/change-password` · authenticated

```jsonc
{ "currentPassword": "…", "newPassword": "…", "confirmPassword": "…" }
```

Same effect as a reset: other sessions end.

| Code | Status | |
|---|---|---|
| `auth.invalid_credentials` | 400 | `currentPassword` is wrong |
| `validation.password_policy` | 400 | |
| `validation.password_reused` | 400 | |

### `GET /auth/me` · authenticated

Returns the current user with roles and effective permissions. The frontend calls this on
load to rebuild its shell from a stored token, and it is authoritative — a token minted
before a role change still carries the old claims.

---

## Users

All under `/users`, all requiring authentication plus the named permission.

| Method | Path | Permission | |
|---|---|---|---|
| `GET` | `/users` | `users.read` | Paged directory. Query: `search`, `status`, `siteId`, `role`, `page`, `pageSize` (≤200), `sortBy` (`createdAt`, `email`, `lastLogin`, `name`), `sortDescending` |
| `GET` | `/users/{id}` | `users.read` | Full record with roles, effective permissions and site scope |
| `POST` | `/users` | `users.create` | `201`. Omit `password` and the account cannot be signed into until the user sets one via forgot-password |
| `PUT` | `/users/{id}` | `users.update` | Profile and site scope. Roles and status have their own endpoints |
| `PUT` | `/users/{id}/status` | `users.deactivate` | `{ "status": "Suspended", "reason": "…" }` |
| `PUT` | `/users/{id}/roles` | `users.assign_roles` | `{ "roles": ["Technician"] }` — replaces the set, so send the desired end state. `roles` is required; `[]` removes every role |

Two guards apply to the last two:

| Code | Status | |
|---|---|---|
| `user.cannot_modify_self` | 403 | You cannot change your own roles or status. Checked *before* role resolution |
| `user.last_administrator` | 403 | This is the only active account that can assign roles |

Both role and status changes rotate the user's security stamp, so the change takes effect
at their next request rather than when their access token happens to expire.

---

## Roles

| Method | Path | Permission | |
|---|---|---|---|
| `GET` | `/roles` | `roles.read` | With user and permission counts |
| `GET` | `/roles/permissions` | `roles.read` | The whole catalogue, grouped by module — backs the permission picker |
| `GET` | `/roles/{id}` | `roles.read` | |
| `POST` | `/roles` | `roles.manage` | `201` |
| `PUT` | `/roles/{id}` | `roles.manage` | Name and description |
| `PUT` | `/roles/{id}/permissions` | `roles.manage_permissions` | Replaces the set. `permissions` is required |
| `DELETE` | `/roles/{id}` | `roles.manage` | `204` |

| Code | Status | |
|---|---|---|
| `validation.role_name_already_in_use` | 409 | Case-insensitive |
| `validation.unknown_permission` | 400 | Not in the catalogue. `errors.permissions` lists the offenders |
| `role.system_role_immutable` | 403 | Built-in roles cannot be renamed or deleted — they *can* be re-permissioned |
| `role.in_use` | 409 | Still assigned to someone |
| `user.last_administrator` | 403 | Removing `users.assign_roles` from the only role that gives it to an active account |

---

## Health

| Path | |
|---|---|
| `GET /health/live` | Is the process up? Does not touch the database — a failing dependency should not get the container restarted into the same failure |
| `GET /health/ready` | Should this instance receive traffic? Includes the database |

---

## Token contents

Decode an access token and you will find:

| Claim | |
|---|---|
| `sub` | User id |
| `jti` | Token id, unique per issue |
| `email`, `name` | |
| `sst` | Security stamp at issue time. Validated on every request; a mismatch is a 401 `auth.unauthenticated` |
| `site` | Primary site id, when set |
| `role` | One per role |
| `perm` | One per effective permission |

Short claim names rather than the long `schemas.xmlsoap.org` URIs .NET maps to by default:
smaller tokens, and legible when pasted into a decoder.

The permissions in the token are what authorization checks, which is why it is short-lived
and why the security stamp exists. See
[`docs/architecture.md` §3](architecture.md) for the revocation model.
