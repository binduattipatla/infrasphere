# InfraSphere

Integrated Facilities Management platform — facilities, assets, maintenance operations,
workplace services, vendor management, compliance and space utilisation in one system.

**All seven modules are in.** Identity and access control, the asset register,
maintenance with planned work, vendors and contracts, the helpdesk, compliance and space —
each with its API, its screens, its scoping rules and its tests. The design behind each
is in [`docs/ifm-module-analysis.md`](docs/ifm-module-analysis.md); every endpoint is in
[`docs/api.md`](docs/api.md).

Not built yet, because they need file storage: attachments on assets, vendors and tickets,
asset meter readings, and floor plan images.

---

## Getting it running

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), [Node 20+](https://nodejs.org)
and Docker (or a PostgreSQL 14+ you point the connection string at).

> **In VS Code?** [`docs/vscode-setup.md`](docs/vscode-setup.md) walks through it from an
> empty machine: extensions, the HTTPS certificate, F5 debugging across both halves, and
> the things that commonly go wrong. The repository ships `.vscode/` config, so F5 works on
> a fresh clone.

```bash
# 1. Dependencies — PostgreSQL on 5432, Mailpit on 8025
docker compose up -d

# 2. API — applies migrations and seeds on startup in Development
cd src/InfraSphere.Api
dotnet run
#    → https://localhost:5443  |  http://localhost:5080
#    → Swagger UI at /swagger

# 3. Frontend, in a second terminal
cd frontend
npm install
npm run dev
#    → http://localhost:5173
```

Sign in with the bootstrap administrator from `appsettings.Development.json`:

| | |
|---|---|
| Email | `admin@infrasphere.local` |
| Password | `ChangeMe!Locally2026` |

That account is created **only when the users table is empty**, so it cannot silently
reappear later. Change the password after the first sign-in.

In Development, `Seed:SeedDemoData` also creates a sample site (`PHX-01`) with a small
location tree and a starter category tree, so there is somewhere to register an asset
straight away. It does nothing once any site or category exists.

### First run without Docker

```bash
createdb infrasphere
psql -c "CREATE USER infrasphere WITH PASSWORD 'infrasphere'; GRANT ALL ON DATABASE infrasphere TO infrasphere;"
dotnet ef database update --project src/InfraSphere.Infrastructure --startup-project src/InfraSphere.Api
```

---

## How it is laid out

```
InfraSphere.sln
├── src/
│   ├── InfraSphere.Domain           Entities, enums, the permission catalogue. No packages.
│   ├── InfraSphere.Application      Use cases, DTOs, and the interfaces the outer layers implement. No packages.
│   ├── InfraSphere.Infrastructure   EF Core, PostgreSQL, password hashing, JWT issuing, email.
│   └── InfraSphere.Api              Controllers, JWT wiring, permission-based authorization.
├── tests/
│   ├── InfraSphere.UnitTests        Domain + Application + security primitives, all in memory.
│   └── InfraSphere.IntegrationTests The real API against a real PostgreSQL.
├── frontend/                        React 18 + TypeScript + Vite.
├── db/schema.sql                    Human-readable DDL contract for the schema.
└── docs/                            Architecture, branching strategy, module analysis, API reference.
```

Dependencies point inwards only: `Api → Infrastructure → Application → Domain`. Domain and
Application have **no package references at all** — that is enforced by their `.csproj` files
and is what makes the whole business layer unit-testable with plain fakes and no database.

Full reasoning in [`docs/architecture.md`](docs/architecture.md).

---

## What the foundation delivers

**Identity and authentication**

- Registration, sign-in, sign-out, sign-out-everywhere
- Password reset by emailed single-use token, and self-service password change
- PBKDF2-HMAC-SHA256 password hashing at 210,000 iterations, in a self-describing format
  so the work factor can be raised later without invalidating existing accounts
- Account lockout after repeated failures, expiring on its own
- Short-lived JWT access tokens with rotating refresh tokens, and reuse detection

**Access control**

- 39 permissions across 7 modules, 10 seeded roles
- Endpoints name a *permission*, never a role: `[RequiresPermission(Permissions.Assets.Read)]`
- Policies are manufactured on demand, so a new permission works the moment it is written
- Security-stamp validation, which is what makes revocation take effect without a token blacklist

**Frontend**

- Sign-in, registration, forgot-password and reset-password pages
- Session restore from a stored refresh token, with concurrent refreshes collapsed onto one request
- Permission-gated routes and navigation

**API standards**

- One error document for every failure, whichever part of the pipeline produced it, with a
  stable `code` and a `traceId`
- A correlation id on every request, in the response header, the error body and every log line
- Structured request logging to the console and a rolling JSON file; bodies and tokens never logged
- Validation on every request DTO, with field errors keyed by the name the client sent

**Asset master**

- Seven tables — categories, locations, assets, lifecycle history, documents, meters,
  readings — as EF Core entities, a migration and DDL
- The database itself enforces that an asset's location is in the asset's site

**Asset register** (Sprint 2)

- Register, edit, change status, relocate or transfer, retire and dispose — every change
  appends a lifecycle event in the same transaction, and nothing is ever deleted
- Site scoping built once (`SiteScope`): users see their primary and assigned sites, and
  an asset elsewhere answers 404 as if it did not exist
- Transfers between sites have their own permission and an audit entry, because they
  change who can see the asset
- Optimistic concurrency on edits through PostgreSQL's `xmin`: a stale save is a 409,
  never a silent overwrite
- Category and location trees with materialised paths, so "everything under HVAC" is an
  index prefix match
- Assemblies: components stay at their parent's site, cycles are refused, and an
  assembly cannot be retired or transferred while its components are in service
- Site and location administration, and category management under the new
  `assets.manage_categories` permission
- Not yet: document attachments and meter readings. Their tables exist; the endpoints
  need object storage and come with Maintenance

**Maintenance** (Sprint 3)

- Work orders with an explicit state machine — one transition table, one endpoint and one
  permission per move, and a log entry for every one
- Cost approval above a configurable threshold; the person who completed a job cannot
  verify it; only the assignee (or a supervisor) works the job
- Checklists, labour and parts logging, with actual cost and labour totals
- Completed work appears on the asset's own history
- Planned maintenance: plans against one asset or a whole category, raised by a scheduler
  in site-local time, idempotent under a unique index
- Screens: the work queue, the work order page (actions offered from what the server
  allows), the plans list and editor

**Vendors** (Sprint 4)

- Vendors, contacts, contracts with per-priority SLAs, and evaluations
- Vendor users — accounts linked to a vendor contact — see only their own company's work,
  applied as one query predicate, the same pattern as site scoping
- Assignment refuses an inactive or uninsured vendor, in the assignment path itself
- A contracted resolution time becomes the job's due date
- Evaluations store the period's work-order figures beside the scores; performance
  (on-time rate, average response and resolution) is computed, never typed in
- Screens: the vendor register, and a vendor page for details, contacts, contracts and
  evaluations; vendors are offered on work-order assignment

**Helpdesk** (Sprint 5)

- Service requests, raisable by anyone at any site — including self-registered users —
  on a mobile-first form
- Requesters see only their own tickets; the helpdesk sees its sites'
- An SLA clock that pauses while waiting on the requester or on parts; a reply from the
  requester restarts it; breaches are an indexed query
- Categories and per-category SLA policies, with seeded defaults
- Internal notes the requester never sees; satisfaction ratings after resolution
- Escalation into a work order, and completing that work order resolves the ticket
- Resolved tickets close themselves after five days

**Compliance** (Sprint 6)

- Statutory obligations by regime, per site or asset, recurring on a schedule
- Status computed from evidence — compliant, due soon, overdue, or non-compliant after a
  failed check — never typed in
- Attestations with the certificate or report reference, append-only; a failure can raise
  a corrective work order in the same call
- A compliance summary per site and regime, and the platform audit trail for `audit.read`

**Space** (Sprint 7)

- Workspaces in the location tree, allocated to people or teams with capacity enforced
- Headcount readings, deduplicated, and utilisation per location — seats, allocation,
  average and peak occupancy

**Administration screens** (Sprint 2)

- Users: directory with filters and paging, create, profile and site scope, roles,
  status — with the self-modification and last-administrator guards surfaced in the UI
- Roles: list, create, rename, re-permission with a module-grouped picker, delete
- Sites: list, create, edit, and each site's location tree

### Security decisions worth knowing about

| Decision | Why |
|---|---|
| Sign-in returns one message for every failure — unknown address, wrong password, locked account — and spends the same time on each | Otherwise the endpoint is a free membership oracle, and a lockout that checked the password would tell an attacker when a guess was right |
| Forgot-password always reports success | Same reason |
| Refresh and reset tokens are stored as SHA-256 digests | A database disclosure yields nothing usable |
| Refresh tokens rotate; replaying a rotated one revokes every session for that user | A replayed token means the value leaked, and there is no way to tell the thief from the client |
| Any credential or role change rotates the user's security stamp | A password reset genuinely ends every session, not just the current one |
| The access token carries permissions as claims | Authorization needs no database round trip; the 15-minute lifetime bounds the staleness, and the security stamp closes the gap |
| An administrator cannot change their own roles or status | Privilege changes go through a second person |
| The last account able to assign roles cannot be demoted or deactivated, and the last role granting that ability cannot lose it | Otherwise one careless edit leaves an estate nobody can administer |

---

## Working on it

```bash
dotnet build InfraSphere.sln                   # build everything
dotnet test tests/InfraSphere.UnitTests        # in memory, seconds
dotnet test tests/InfraSphere.IntegrationTests # real PostgreSQL — needs Docker, see docs/testing.md
cd frontend && npm run typecheck      # frontend types
cd frontend && npm run build          # production bundle
```

### Migrations

The EF Core model is the source of truth; `db/schema.sql` is the readable contract that
mirrors it. After changing an entity or a configuration:

```bash
dotnet ef migrations add <Name> \
  --project src/InfraSphere.Infrastructure \
  --startup-project src/InfraSphere.Api

dotnet ef database update \
  --project src/InfraSphere.Infrastructure \
  --startup-project src/InfraSphere.Api
```

Then update `db/schema.sql` to match. CI fails a build whose model has changes with no
migration, and fails one whose migrations do not apply cleanly to an empty database.

### Adding a permission

1. Add the constant and its `Definition` to `Domain/Constants/Permissions.cs`.
2. Grant it to whichever roles in `Domain/Constants/SystemRoles.cs` should start with it.
3. Use it: `[RequiresPermission(Permissions.YourModule.YourAction)]`.

No migration and no policy registration. The seeder reconciles the `permissions` table
against the catalogue on every startup, and the policy provider manufactures the policy on
first use. Mirror the constant in `frontend/src/auth/permissions.ts` if the UI needs it.

Note that the seeder is deliberately additive: it grants a role its default permissions
only when it *creates* that role. An administrator's later re-permissioning survives the
next deployment, and nothing is ever revoked by a restart.

### Upgrading a Sprint 1 database

Each sprint's tables arrive by migration, applied as usual. Sprint 2 also added one
permission, `assets.manage_categories`. Because the seeder never re-grants permissions to
a role that already exists, an estate created on Sprint 1 starts with nobody holding it.
Sign in as an administrator, open **Roles → System Administrator** (and **Facility
Manager**, if you want its default), tick `assets.manage_categories` and save.

---

## Configuration

Everything below is read from `appsettings.json`, overridden by
`appsettings.{Environment}.json`, then by environment variables prefixed `InfraSphere_`
(`__` separates the nesting levels).

| Setting | Default | Notes |
|---|---|---|
| `ConnectionStrings:InfraSphere` | — | Npgsql connection string. Required. |
| `Database:MigrateOnStartup` | `false` | On in Development. Leave off elsewhere: parallel instances will race, and a failed migration takes the app down rather than failing a deployment step. |
| `Jwt:SigningKey` | — | ≥32 bytes. **Startup refuses to run without it outside Development.** |
| `Jwt:AccessTokenLifetime` | `00:15:00` | The upper bound on how long a revoked session survives. |
| `Jwt:RefreshTokenLifetime` | `7.00:00:00` | |
| `Auth:SelfRegistrationEnabled` | `true` | Turn off for a private estate. |
| `Auth:RequireEmailConfirmation` | `false` | When on, registration creates a dormant account and issues no tokens. |
| `Auth:MaxFailedAccessAttempts` | `5` | `0` disables lockout. |
| `Auth:LockoutDuration` | `00:15:00` | |
| `Auth:FrontendBaseUrl` | `http://localhost:5173` | Used to build the password reset link. |
| `Auth:SecurityStampCacheDuration` | `00:00:30` | How long a revoked session can keep working. `00:00:00` checks every request. |
| `Serilog:WriteTo` | console + `logs/infrasphere-<date>.log` | The file is compact JSON, rolls daily, 14 kept. |
| `Cors:AllowedOrigins` | `["http://localhost:5173"]` | Never wildcarded — the API allows credentials. |
| `Seed:AdministratorEmail` / `Password` | empty | Used **only** when the users table is empty. |
| `Maintenance:ApprovalThreshold` | `5000` | A draft estimated above this must be approved before assignment. |
| `Maintenance:SchedulerEnabled` | `true` | Runs planned maintenance generation in this process. Turn off on all but one instance if you like; generation is idempotent either way. |
| `Maintenance:SchedulerInterval` | `01:00:00` | How often due plans are checked. |
| `Helpdesk:AutoCloseAfter` | `5.00:00:00` | A resolved ticket nobody reopens is closed after this long. |
| `Helpdesk:SchedulerEnabled` | `true` | Runs the auto-close job in this process. |
| `Auth:ReturnRefreshTokenInBody` | `false` (`true` in Development) | The refresh token always travels in an httpOnly cookie; this also returns it in the body, for clients without a cookie jar. |
| `Jwt:SigningKeyFile` | — | Read the signing key from a file — a mounted Docker or Kubernetes secret — instead of configuration. |
| `Email:Provider` | `Console` | `Smtp` to send through `Email:Smtp:Host`/`Port`/`Username`/`Password`, from `Email:FromAddress`. Mailpit from `docker compose` listens on 1025. |
| `ForwardedHeaders:Enabled` | `false` | Trust `X-Forwarded-For`/`-Proto` from `ForwardedHeaders:KnownProxies` (IPs) or `KnownNetworks` (CIDR). |

Generate a signing key:

```bash
export InfraSphere_Jwt__SigningKey=$(openssl rand -base64 48)
```

### Before this goes anywhere real

The platform supports each of these; a deployment still has to switch them on.

- [ ] Supply the signing key from a secret store: `InfraSphere_Jwt__SigningKey`, or a mounted file via `Jwt:SigningKeyFile`
- [ ] Set `Email:Provider` to `Smtp` and point `Email:Smtp` at your relay — the console sender writes reset links to the log
- [ ] Leave `Database:MigrateOnStartup` off and run `dotnet InfraSphere.Api.dll --migrate-only` as a release step; it migrates, seeds and exits
- [ ] Clear the `Seed:*` values once the first administrator exists
- [x] The refresh token is an httpOnly, Secure, SameSite=Strict cookie; keep `Auth:ReturnRefreshTokenInBody` off for browser deployments
- [ ] Behind a proxy, set `ForwardedHeaders:Enabled` and its `KnownProxies` or `KnownNetworks`, or audit entries will record the proxy's address
- [ ] Run one instance with the schedulers on, or all of them — planned maintenance and helpdesk auto-close are idempotent either way

---

## Documentation

| | |
|---|---|
| [VS Code setup](docs/vscode-setup.md) | From an empty machine to F5, and what to do when it breaks |
| [Architecture](docs/architecture.md) | Layering, the request path, and the decisions behind both |
| [API standards](docs/api-standards.md) | The error document, validation, paging, correlation and logging rules every endpoint follows |
| [Asset master design](docs/asset-master-design.md) | The asset tables, their relationships, and the decisions behind them |
| [Testing](docs/testing.md) | The two suites, how to run them, and how to add a test |
| [IFM module analysis](docs/ifm-module-analysis.md) | Assets, Maintenance, Vendors, Helpdesk — entities, workflows, and what each needs from Sprint 1 |
| [Branching strategy](docs/branching-strategy.md) | Branches, naming, review and release |
| [API reference](docs/api.md) | Every endpoint, its permission, and its error codes |
| [`docs/api.http`](docs/api.http) | Clickable requests for the REST Client extension — walks through the interesting behaviour |
| [`db/schema.sql`](db/schema.sql) | The schema as DDL, with the reasoning per table |
