# InfraSphere — system architecture

Sprint 1. Covers the layering, the technology choices, and the request path through
authentication and authorization. Written to explain *why*, not to restate what the code
already says.

---

## 1. The shape

Four projects, dependencies pointing inwards only.

```
┌──────────────────────────────────────────────────────────────┐
│  InfraSphere.Api                                             │
│  Controllers · JWT bearer wiring · permission policies       │
│  Correlation · request logging · exception middleware        │
│  Swagger · health checks                                     │
└───────────────┬──────────────────────────────────────────────┘
                │ depends on
┌───────────────▼──────────────────────────────────────────────┐
│  InfraSphere.Infrastructure                                  │
│  EF Core + Npgsql · PBKDF2 hashing · JWT issuing · email     │
│  Implements the interfaces Application declares              │
└───────────────┬──────────────────────────────────────────────┘
                │ depends on
┌───────────────▼──────────────────────────────────────────────┐
│  InfraSphere.Application            (no package references)  │
│  AuthService · UserService · RoleService · DTOs              │
│  Declares IUserRepository, IPasswordHasher, IEmailSender, …  │
└───────────────┬──────────────────────────────────────────────┘
                │ depends on
┌───────────────▼──────────────────────────────────────────────┐
│  InfraSphere.Domain                 (no package references)  │
│  Entities · enums · the permission catalogue                 │
└──────────────────────────────────────────────────────────────┘
```

**Domain and Application have zero package references.** That is not decoration — it is
the constraint that makes everything else hold. A layer that cannot reference EF Core
cannot leak a `DbSet` into a service signature, cannot lazily load a navigation property
inside a business rule, and cannot be tested only by standing up a database. The empty
`<ItemGroup>` in `InfraSphere.Domain.csproj` is there as a reminder to whoever is about to
add one.

The practical payoff is in `tests/`: the entire authentication and RBAC rule set — lockout,
token rotation, reuse detection, reset expiry, the administrator guards — is tested with
hand-written in-memory fakes, no database, and a clock the test advances by hand. Testing
a 15-minute lockout takes microseconds.

### What lives where

| Question | Layer |
|---|---|
| What *is* a user, a role, a permission? | Domain |
| What happens when someone signs in? | Application |
| How is a password hashed? Where do users come from? | Infrastructure |
| What HTTP status does that map to? | Api |

Domain is anaemic on purpose here: sprint 1 is mostly identity plumbing, and there is
little genuine domain behaviour to model. The exceptions —`User.CanSignIn`,
`RefreshToken.Revoke`, `PasswordResetToken.IsRedeemable` — are on the entities because
those rules must not drift between the endpoints that use them. When Assets and Maintenance
arrive, that is where real domain behaviour (asset lifecycle, work-order state machines,
SLA clocks) belongs.

---

## 2. Technology, and why

| Choice | Reasoning |
|---|---|
| **ASP.NET Core 8** | LTS through November 2026. `Microsoft.AspNetCore.App` is a framework reference, not a package, so the API surface ships with the runtime. |
| **PostgreSQL 16** | Partial indexes (used for `employee_number`), `jsonb` for audit payloads, and native `timestamptz`. All three are load-bearing here rather than nice-to-have. |
| **EF Core 8 + Npgsql** | Migrations are the schema's source of truth; `AsSplitQuery` keeps the roles-and-permissions load from multiplying rows. |
| **Custom identity tables, not ASP.NET Core Identity** | Identity brings two-factor, external logins, claims-per-user and a `TUser` generic that leaks into every signature. InfraSphere needs *permission*-based authorization with site scoping, which Identity does not model. The parts actually worth having — PBKDF2 hashing, security stamps, lockout — are about 200 lines, and they are in this repo where they can be read. |
| **PBKDF2-HMAC-SHA256** | In the base class library: no extra dependency, no native binaries. Argon2id is stronger but every .NET option is a third-party native package. The version tag in the stored hash is the seam to add it at. |
| **React 18 + TypeScript + Vite** | Vite's dev server proxies `/api`, which removes CORS from the local loop entirely. |
| **Hand-written CSS with custom properties** | Sprint 1 is six screens. A token layer plus a few components is less to carry than a build-time framework, and every colour is one custom property away from a design system swap. |
| **Central Package Management** | Every version pinned in `Directory.Packages.props`, so two projects cannot end up on different versions of the same package. |

---

## 3. A request, end to end

### Signing in

```
POST /api/v1/auth/login
   │
   ├─ [ApiController] validates the DTO's shape (required, length, email format)
   │     └─ fails → 400 with a ProblemDetails carrying per-field errors
   │
   ├─ AuthController → IAuthService.LoginAsync
   │
   ├─ Look the user up by normalized_email (upper-invariant, unique index)
   │     └─ not found → hash a dummy password anyway, then return the generic failure
   │
   ├─ Locked out? → the same generic failure, audited, without checking the
   │  password: the lockout must not confirm the address or a correct guess
   ├─ Verify the PBKDF2 hash in constant time
   │     └─ wrong → increment the counter, lock out at the threshold, generic failure
   │
   ├─ Only now check account status. Reporting "suspended" to an anonymous
   │  caller would confirm the address exists.
   │
   ├─ Mint the access token: sub, jti, email, name, security stamp, site,
   │  one `role` claim per role, one `perm` claim per effective permission
   ├─ Mint an opaque refresh token; store only its SHA-256 digest
   │
   └─ One SaveChangesAsync commits the sign-in stamp, the new refresh token
      and the audit entry together
```

The audit entry and the state change it describes commit in the same transaction. A
rolled-back change can never leave a log line claiming it happened. The one exception is
`WriteImmediatelyAsync`, used for rejected sign-ins where there is no transaction to join —
it opens its own short-lived `DbContext` so it cannot accidentally commit whatever else is
pending on the request's.

### An authorized request

```
GET /api/v1/users     Authorization: Bearer …
   │
   ├─ CorrelationIdMiddleware: take X-Correlation-ID or generate one. It becomes
   │  the trace id, goes on every log line, and is returned in the response
   ├─ Request logging: one summary line when the request completes
   ├─ ExceptionHandlingMiddleware: catches anything thrown below
   ├─ StatusCodePages: gives a bodiless 401/403/404/405 the standard error body
   │
   ├─ JwtBearer: signature, issuer, audience, lifetime (30s skew, not the 5min default)
   │
   ├─ OnTokenValidated → SecurityStampValidator
   │     └─ Does the token's `sst` still match the user's current stamp,
   │        and is the account still Active?  (cached 30s)
   ├─ UserLogContext: the user id joins the correlation id on every log line
   │     └─ no → 401. This is what makes revocation work without a blacklist.
   │
   ├─ [RequiresPermission("users.read")]
   │     └─ PermissionPolicyProvider manufactures the policy on first use
   │     └─ PermissionAuthorizationHandler checks for a matching `perm` claim
   │        — no database round trip
   │
   └─ UsersController → IUserService → repository → projected straight into a DTO
```

### The revocation model

Putting permissions in the token means authorization costs nothing per request, and it
means a revoked permission survives in tokens already issued. Three mechanisms bound that:

1. **Access tokens live 15 minutes.** That is the worst case for a stale permission.
2. **Anything that must bite immediately rotates the security stamp** — deactivation, a
   password reset, a password change, a role change, sign-out-everywhere. Every token
   carrying the old stamp is refused at the next request.
3. **The stamp lookup is cached 30 seconds**, so a busy API is not issuing a query per
   request. That is the real revocation latency: up to 30 seconds, versus 15 minutes
   without it. `Auth:SecurityStampCacheDuration` is the one setting to tune; zero re-reads
   the stamp on every request.

The alternative — a token blacklist — needs shared state, an eviction policy, and a lookup
on every request. The stamp achieves the same thing with a column the user record already
has to carry.

---

## 4. Access control

**Roles are configuration. Permissions are the contract.**

An endpoint names a permission and never a role:

```csharp
[RequiresPermission(Permissions.Maintenance.Approve)]
public async Task<IActionResult> Approve(Guid id) { … }
```

An endpoint that checked for `"Facility Manager"` would break the day someone created a
"Regional Facility Manager" who should also have been allowed in — and it would break by
silently refusing, which is the worst way to find out. Roles are a bundle of permissions an
administrator can re-cut at runtime; the code is written against the permissions.

Three consequences fall out of that:

- **The catalogue is code.** `Domain/Constants/Permissions.cs` is the single source of
  truth. The seeder reconciles the `permissions` table against it on every startup, so
  adding a permission needs no migration and the two cannot drift.
- **Policies are manufactured on demand.** `PermissionPolicyProvider` builds a policy for
  any `perm:<name>` on first use, so a new permission works the moment it is written. The
  alternative — registering forty policies by hand in `Program.cs` — is a step that is easy
  to forget and fails *open* if the policy name is simply absent.
- **Built-in roles can be re-permissioned but not renamed or deleted.** What a role may do
  is configuration; its name is referenced by configuration elsewhere, and its existence is
  what the seeder relies on.

### Site scope

`user_sites` answers *where* a user may act, independently of *what* they may do. A user
holding `platform.global_scope` bypasses it. The table and the permission exist now so the
operational modules can be built against a scope model that is already in the schema —
retrofitting site scoping onto a live asset register is a migration nobody enjoys.

### The guards

`UserService` refuses two changes outright:

- **You cannot change your own roles or status.** Privilege changes go through a second
  person.
- **The last active account able to assign roles cannot be demoted or deactivated.**
  Without this, one careless edit leaves an estate that can only be recovered by hand in
  the database.

The self-check runs *before* role resolution, so an administrator editing themselves is
refused for that reason rather than for an unrelated one.

`RoleService` closes the same hole from the other side: `users.assign_roles` cannot be
removed from a role when no active account holds it through any other role. Otherwise the
last administrator could be left untouched and their role emptied.

---

## 5. Data

Ten identity tables, plus the seven of the asset master described in
[`asset-master-design.md`](asset-master-design.md). `db/schema.sql` carries the DDL with
per-table reasoning; the highlights:

- **`normalized_email`** is upper-invariant with a unique index. Sign-in is
  case-insensitive without depending on a case-insensitive collation, which is a property
  of the *application*, not of whichever database it happens to run on.
- **`employee_number`** has a *partial* unique index (`WHERE employee_number IS NOT NULL`).
  Numbers are unique when present, but vendor contacts and service accounts legitimately
  have none, and a plain unique index would allow only one such row.
- **Token tables store digests, never values.** `refresh_tokens.replaced_by_token_hash`
  records what rotated a token, which is what makes a later replay recognisable as reuse
  rather than a stray retry.
- **`audit_logs` is append-only** with a `jsonb` details column. Nothing in the application
  updates or deletes a row. `actor_email` is denormalised so the trail stays readable after
  the account is deleted and the foreign key goes null.
- **Timestamps are stamped centrally** in `SaveChangesAsync`, so they cannot be forgotten
  and every row in one transaction gets an identical value.
- **A column default that differs from the CLR default needs a sentinel.** `users.status`
  defaults to Active while the enum's zero is PendingActivation; `is_active` and
  `succeeded` default to true while a bool's zero is false. EF Core leaves a CLR-default
  value out of the INSERT and lets the database fill it in, so without `HasSentinel` a
  pending account was stored active and a failed sign-in was stored as a success. The
  asset tables avoid the problem by having no such defaults.

---

## 6. Errors

Expected failures are values, not exceptions. `Result` / `Result<T>` carries a status, a
stable code and per-field messages; `ApiControllerBase` maps status to HTTP in one place.
A duplicate email, a bad password and an expired token are all normal outcomes, and making
them exceptions would mean the happy path reads as a series of `catch` blocks.

Every failure response is the same shape:

```json
{
  "status": 401,
  "title": "Authentication is required.",
  "detail": "The email address or password is incorrect.",
  "instance": "/api/v1/auth/login",
  "code": "auth.invalid_credentials",
  "traceId": "c0ffee1234567890abcdef1234567890"
}
```

Clients branch on `code`. `detail` is prose and may be reworded, so nothing should parse
it.

The document is built in exactly one place, `Api/Common/ApiProblem.cs`, and four things
call it: `ApiControllerBase` for a failed `Result`, the model-binding handler, the
status-code handler for the bodiless 401/403/404/405 the framework produces, and
`ExceptionHandlingMiddleware`. A client has one error format, whichever of them answered.
The full contract is [`api-standards.md`](api-standards.md).

Genuine faults reach `ExceptionHandlingMiddleware`, which logs the detail and returns only
a trace id — outside Development, where the full exception is included. It walks the
inner exceptions, because EF Core wraps the provider's error, and classifies what it
finds: a unique violation that raced past the service's own check becomes a 409, a lost
optimistic-concurrency race a 409, an unreachable database a 503. A fault that maps to a
4xx is logged as a warning; only a 5xx is an error.

---

## 7. Logging

Serilog, to the console and to a rolling JSON file under `logs/`.

Every request gets a correlation id — the caller's `X-Correlation-ID` if it sent a
well-formed one, otherwise generated. It replaces `HttpContext.TraceIdentifier`, so the
`traceId` in an error body, the response header and the `CorrelationId` on every log line
are one value. Once authentication has run, the user id is on every line too.

Request bodies, query strings and headers are never logged: this API's requests carry
passwords and tokens.

---

## 8. Known limits

Recorded here rather than discovered later.

| | |
|---|---|
| **Email is a console stub.** | `ConsoleEmailSender` writes the reset link to the application log. Anyone who can read the log can reset any password. Replace before any shared environment. |
| **The refresh token is in `localStorage`.** | The API returns it in the response body, so the browser has to put it somewhere. The end state is an httpOnly, Secure, SameSite=Strict cookie scoped to the refresh endpoint. Rotation and reuse detection limit the damage meanwhile. |
| **No rate limiting.** | Lockout caps attempts per *account*; nothing caps attempts per IP, so credential stuffing across many accounts is unthrottled. ASP.NET Core 8's built-in rate limiter is the intended fix. |
| **Email confirmation is a flag, not a flow.** | `RequireEmailConfirmation` creates a dormant account, but no confirmation token or endpoint exists yet. |
| **The asset master is schema only.** | Tables, entities and constraints exist and are tested; no service or endpoint reads or writes them yet. That, and the row-level site scoping they are designed for, is Sprint 2. |
| **The stamp cache is per instance.** | Each API instance caches security stamps in its own memory, so a revocation reaches each one within the cache duration independently. Fine at this size; a shared cache or a shorter duration is the answer if it stops being. |
| **Audit IP addresses are unreliable behind a proxy.** | `ForwardedHeaders` is not configured, so `RemoteIpAddress` is the proxy's. Diagnostic only; never an access-control input. |
| **The permission catalogue is not versioned.** | Removing a permission from the code leaves the row in the database (deliberately — dropping it would silently revoke access), but nothing reports the orphan. |
