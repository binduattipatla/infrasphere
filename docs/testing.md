# Testing

Two suites, with different jobs.

| | Unit | Integration |
|---|---|---|
| Project | `tests/InfraSphere.UnitTests` | `tests/InfraSphere.IntegrationTests` |
| Runs against | In-memory fakes, a hand-advanced clock | The real API in memory, a real PostgreSQL |
| Needs | Nothing | Docker, or a PostgreSQL you point it at |
| Takes | Seconds | About a minute, mostly starting the database |
| Proves | The business rules are right | The rules still hold once HTTP, EF Core and the database are involved |

```bash
dotnet test                                    # everything
dotnet test tests/InfraSphere.UnitTests        # no database needed
dotnet test tests/InfraSphere.IntegrationTests
```

---

## Unit tests

Lockout, token rotation, reuse detection, reset expiry, the administrator guards, the
permission catalogue, the asset lifecycle rules, validation attributes and the error-key
conventions. Run them on every save.

They use hand-written fakes instead of a mocking library. A fake repository is a list; a
test reads as what the service did to it.

What they cannot see is anything the fakes do not model: SQL translation, constraints,
column defaults, which navigation properties a query actually loaded, routing, model
binding, middleware. The defects found while the integration suite was being written were
all in those gaps.

---

## Integration tests

`InfraSphereApiFactory` starts the API through `WebApplicationFactory<Program>`, applies
the migrations to an empty database, runs the seeder, and hands tests an `HttpClient`.

| File | Covers |
|---|---|
| `AuthFlowTests` | Registration, sign-in, lockout, token rotation and reuse detection, sign-out, password reset and change |
| `AuthorizationTests` | 401 and 403, permission enforcement, revocation taking effect on the next request |
| `UserAdministrationTests` | Create, the directory's filters, sorting and paging, profile and site-scope edits, the self-modification guard |
| `RoleAdministrationTests` | The catalogue, custom roles, built-in role rules, the last-administrator guard |
| `ErrorContractTests` | Everything in [`api-standards.md`](api-standards.md): one error shape, correlation ids, nothing leaked by a fault |
| `PersistenceTests` | Migrations, seeding, timestamps, column defaults, partial unique indexes, audit trail survival |
| `AssetMasterSchemaTests` | The asset tables: relationships, and every state the database is meant to refuse |
| `ComplianceAndSpaceTests` | A failed check raising remedial work and filtering as non-compliant in SQL; the audit trail; desk capacity and utilisation |
| `HelpdeskTests` | The requester scope, seeded SLAs, the pausing clock, and escalation resolved by the work order |
| `VendorTests` | A linked vendor user seeing and working only their company's jobs; an uninsured vendor refused on assignment |
| `MaintenanceTests` | A work order from draft to closed across two people, an illegal transition, and PPM generation raising each job once |
| `AssetRegisterTests` | The asset API end to end: lifecycle and history, site scoping, `xmin` concurrency, transfers under the composite site key, category subtree filters |

### The database

By default **Testcontainers** starts `postgres:16-alpine` and throws it away afterwards.
Docker has to be running.

To use a PostgreSQL you already have, set a connection string:

```bash
# bash
export INFRASPHERE_TEST_CONNECTION="Host=localhost;Port=5432;Database=infrasphere_tests;Username=infrasphere;Password=…"
```

```powershell
# PowerShell
$env:INFRASPHERE_TEST_CONNECTION = "Host=localhost;Port=5432;Database=infrasphere_tests;Username=infrasphere;Password=…"
```

> **The named database is dropped and recreated at the start of every run.** Point this at
> a database that exists for the purpose, never at one with data in it. The role needs
> permission to create databases.

Creating that role once, as a PostgreSQL superuser:

```sql
CREATE ROLE infrasphere LOGIN PASSWORD '…' CREATEDB;
```

### How the suite is put together

- **One host and one database for the whole run.** Starting a container and migrating
  takes seconds; doing it per class would make the suite too slow to run habitually. All
  test classes are in one xUnit collection, so they run one after another.
- **Tests do not clean up, and do not assume a clean table.** Each creates the users,
  roles and sites it needs under generated names, and asserts on those. A test that
  re-permissions a built-in role puts it back.
- **Environment is `Testing`, not `Development`.** The error handler behaves as it does in
  production, which is what the tests assert: a fault says nothing but its trace id.
- **The security-stamp cache is off.** In production a revocation takes up to
  `Auth:SecurityStampCacheDuration` to bite. The tests assert it on the very next request,
  so the fixture sets the duration to zero.
- **Email is captured.** `CapturingEmailSender` replaces the transport and remembers what
  it was asked to send, which is how a test gets a password reset link.
- **`FaultController` exists only in the test host.** The real controllers never throw, so
  the exception middleware is exercised through endpoints that do, on demand.

### Adding a test

Put it in the class for the area, take `InfraSphereApiFactory` in the constructor, and use
the helpers:

```csharp
[Fact]
public async Task A_technician_cannot_read_the_user_directory()
{
    var technician = await _api.CreateUserAsync(SystemRoles.Technician);
    using var client = _api.Authenticated(technician.Session.AccessToken);

    var response = await client.GetAsync("/api/v1/users");

    await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.PermissionDenied);
}
```

`ShouldBeProblemAsync` asserts the status and the code, and also that the response is a
well-formed error document: the right content type, a title, the path, and a trace id that
matches the `X-Correlation-ID` header. Every failure assertion checks the whole contract
for free.

For a rule that lives in the database, go through `_api.WithDbAsync(...)`.

---

## CI

`.github/workflows/ci.yml` runs on every push to `main` or `develop` and on every pull
request. The backend job starts a PostgreSQL 16 service container and points the
integration suite at it with `INFRASPHERE_TEST_CONNECTION`, builds in Release, runs both
suites, and fails if the EF model has changes that no migration covers
(`dotnet ef migrations has-pending-model-changes`). The frontend job type-checks and builds
the bundle.
