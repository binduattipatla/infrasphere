# Running InfraSphere in VS Code

From nothing on the machine to a running full stack with breakpoints in both halves.
Roughly 20 minutes, most of it downloads.

---

## 1. Install the prerequisites

| | Get it | Check it |
|---|---|---|
| **.NET 8 SDK** | <https://dotnet.microsoft.com/download/dotnet/8.0> | `dotnet --version` → `8.0.x` |
| **Node 20+** | <https://nodejs.org> (LTS) | `node --version` → `v20.x` or `v22.x` |
| **Docker Desktop** | <https://docker.com/products/docker-desktop> | `docker --version` |
| **Git** | <https://git-scm.com> | `git --version` |
| **VS Code** | <https://code.visualstudio.com> | |

<details>
<summary><b>Windows</b> — one-liner with winget</summary>

```powershell
winget install Microsoft.DotNet.SDK.8 OpenJS.NodeJS.LTS Docker.DockerDesktop Git.Git Microsoft.VisualStudioCode
```

Then **close and reopen your terminal** so `PATH` picks the new tools up.
</details>

<details>
<summary><b>macOS</b> — Homebrew</summary>

```bash
brew install --cask dotnet-sdk docker visual-studio-code
brew install node git
```
</details>

<details>
<summary><b>Linux (Ubuntu/Debian)</b></summary>

```bash
sudo apt update
sudo apt install -y dotnet-sdk-8.0 nodejs npm git
# Docker: follow https://docs.docker.com/engine/install/ubuntu/
```
</details>

You do **not** need PostgreSQL installed — it runs in a container.

### One extra .NET tool

```bash
dotnet tool install --global dotnet-ef --version 8.0.11
```

If `dotnet ef` is then "not recognised", the global tools directory is not on your `PATH`:

- **Windows** — `%USERPROFILE%\.dotnet\tools`
- **macOS / Linux** — `$HOME/.dotnet/tools` (add `export PATH="$PATH:$HOME/.dotnet/tools"` to your shell profile)

---

## 2. Open the project

```bash
unzip infrasphere-sprint1.zip -d infrasphere
cd infrasphere
code .
```

The repository already has git history, so `git log` works and you can branch straight
away. To push it somewhere:

```bash
git remote add origin https://github.com/nithinsankarbahunadam/infrasphere.git
git push -u origin main
```

**Open the folder that contains `InfraSphere.sln`**, not a subfolder. The C# extension
finds the solution from there; open `src/` on its own and it will not.

### Install the extensions

VS Code will offer the recommended set as soon as you open the folder — accept it. If the
prompt does not appear: `Ctrl/Cmd + Shift + X` → type `@recommended` → install the
Workspace Recommendations.

The ones that matter:

| Extension | Why |
|---|---|
| **C# Dev Kit** (`ms-dotnettools.csdevkit`) | Solution Explorer, IntelliSense, the test runner. Pulls in the C# extension. |
| **ESLint** + **Prettier** | Frontend formatting |
| **Docker** | Start and inspect the containers from the sidebar |
| **REST Client** (`humao.rest-client`) | Makes `docs/api.http` clickable |
| **PostgreSQL** (`ckolkman.vscode-postgres`) | Browse the database without leaving the editor |
| **EditorConfig** | Honours `.editorconfig` |

C# Dev Kit asks you to sign in with a Microsoft account on first use. It is free for
individuals and for organisations under 250 people; if that is a problem, uninstall it and
keep only `ms-dotnettools.csharp`, which needs no sign-in. Everything below still works —
you lose the Solution Explorer and the test-runner UI, not the debugger.

---

## 3. Trust the local HTTPS certificate

Once per machine. Skip it and the browser will refuse `https://localhost:5443`.

```bash
dotnet dev-certs https --trust
```

Accept the prompt. On Linux there is no system trust store to write to — use the `http`
profile on port 5080 instead, which the frontend proxy already points at.

---

## 4. First run

Everything below is wired up as a VS Code task. `Ctrl/Cmd + Shift + P` →
**Tasks: Run Task** → **first-run**. That runs three things in order:

1. `docker compose up -d` — PostgreSQL on 5432, Mailpit on 8025
2. `npm install` in `frontend/`
3. `dotnet ef database update` — creates the schema

If you would rather see it happen in a terminal:

```bash
docker compose up -d
cd frontend && npm install && cd ..
dotnet restore InfraSphere.sln
dotnet ef database update --project src/InfraSphere.Infrastructure --startup-project src/InfraSphere.Api
```

> The migrations are in the repository, under
> `src/InfraSphere.Infrastructure/Persistence/Migrations`. `database update` applies them;
> there is nothing to generate.

Check the database is up before moving on:

```bash
docker compose ps          # postgres should be "healthy"
```

---

## 5. Press F5

`F5` → pick **Full stack (API + frontend)**.

That starts both halves and attaches the debugger to each:

| | |
|---|---|
| API | <http://localhost:5080> · <https://localhost:5443> |
| Swagger | <http://localhost:5080/swagger> |
| Frontend | <http://localhost:5173> |
| Mailpit | <http://localhost:8025> |

Sign in with:

| | |
|---|---|
| Email | `admin@infrasphere.local` |
| Password | `ChangeMe!Locally2026` |

Those come from `appsettings.Development.json` and only seed when the users table is
empty.

The other launch configurations, from the dropdown at the top of the Run panel:

| | |
|---|---|
| **API** | Backend only, opens Swagger automatically |
| **API (no browser)** | Backend only, no browser — what the compound uses |
| **Frontend (Chrome)** | Vite plus a Chrome debugger |
| **Attach to a running .NET process** | For a `dotnet watch run` you started yourself |

### Breakpoints

Both halves debug properly.

- **C#** — click the gutter in `AuthService.cs`, sign in, and execution stops. Hover to
  inspect, and use the Debug Console to evaluate expressions.
- **TypeScript** — click the gutter in `LoginPage.tsx`. Vite's source maps are wired up in
  `launch.json`, so breakpoints bind to your `.tsx` source rather than the bundle.

A good first breakpoint: `AuthService.LoginAsync`, on the line after
`_passwordHasher.Verify(...)`. Sign in with a wrong password and step through the lockout
counter.

---

## 6. The day-to-day loop

**Tasks: Run Task** (`Ctrl/Cmd + Shift + P`) has all of these:

| Task | |
|---|---|
| `build` | Build the solution — also `Ctrl/Cmd + Shift + B` |
| `test` | Run the unit tests |
| `watch-api` | API with hot reload — C# edits apply without a restart |
| `frontend-dev` | Vite dev server on its own |
| `frontend-typecheck` | `tsc --noEmit` |
| `ef-migrations-add` | Prompts for a name, then creates the migration |
| `ef-database-update` | Apply pending migrations |
| `docker-up` / `docker-down` | Start / stop the containers |

Hot reload is worth knowing about: `dotnet watch run` applies most C# edits to the running
process without a restart, and Vite does the same for the frontend. For a change it cannot
apply — a new class, a signature change — `watch` says so and restarts.

### Running tests

With C# Dev Kit: the flask icon in the sidebar lists every test, and you can run or debug
a single one from the gutter. Without it: `dotnet test`, or the `test` task.

The whole suite runs in memory — no database, no clock — so it finishes in seconds and is
safe to run on every save.

### Trying the API without the frontend

Open `docs/api.http` and click **Send Request** above any block. Sign in once and the token
carries into every request below it. The file walks through the interesting behaviour
deliberately: reuse detection, the identical responses for a wrong password and an unknown
account, the password policy reporting every broken rule at once.

Swagger works too — sign in via `/auth/login`, copy the `accessToken`, click **Authorize**
at the top right and paste it in.

### Looking at the database

With the PostgreSQL extension, add a connection:

| | |
|---|---|
| Host | `localhost` |
| Port | `5432` |
| Database | `infrasphere` |
| User | `infrasphere` |
| Password | `infrasphere` |

Or from a terminal:

```bash
docker exec -it infrasphere-postgres psql -U infrasphere -d infrasphere
```

Something worth running early — the RBAC resolution, as SQL:

```sql
SELECT u.email, r.name AS role, p.name AS permission
FROM users u
JOIN user_roles ur ON ur.user_id = u.id
JOIN roles r       ON r.id = ur.role_id
JOIN role_permissions rp ON rp.role_id = r.id
JOIN permissions p ON p.id = rp.permission_id
ORDER BY u.email, p.name;
```

---

## 7. When it does not work

**"The type or namespace name 'X' could not be found" everywhere, with no obvious cause.**
The C# extension has not loaded the solution. `Ctrl/Cmd + Shift + P` →
**.NET: Restart Language Server**. If that does not do it, check the status bar says
`InfraSphere.sln` — if it does not, run **.NET: Open Solution** and pick it.

**`dotnet ef` is not recognised.** The global tools directory is not on `PATH` — see §1.

**"A network-related or instance-specific error… connection refused" on startup.**
PostgreSQL is not up. `docker compose ps` — if `postgres` is missing or unhealthy,
`docker compose up -d` and give it ten seconds. The container has a health check for
exactly this reason.

**Port already in use.** Something else holds 5080, 5443, 5173 or 5432.

```bash
# macOS / Linux
lsof -i :5080
# Windows
netstat -ano | findstr :5080
```

To change the API's ports, edit `src/InfraSphere.Api/Properties/launchSettings.json` and
the matching `ASPNETCORE_URLS` in `.vscode/launch.json`. If you change the HTTP port,
update `VITE_API_PROXY_TARGET` in `frontend/.env.local` too, or the frontend proxy will
point at nothing.

**The browser refuses `https://localhost:5443`.** The dev certificate is not trusted — §3.
Or just use `http://localhost:5080`.

**The frontend loads but every request 404s.** The API is not running, or it is on a
different port than the proxy expects. Check the Network tab: requests should go to
`/api/v1/...` on port 5173 and be proxied. `vite.config.ts` holds the proxy target.

**CORS errors in the console.** You are hitting the API directly instead of through the
proxy — that happens if `VITE_API_BASE_URL` is set to an absolute URL. Leave it unset in
development.

**Sign-in returns 401 with a correct password.** Either the seed never ran (the users table
was not empty, so the bootstrap admin was skipped), or you have locked the account out
after five failed attempts. The lockout clears itself after 15 minutes. To confirm what is
in the database:

```sql
SELECT email, status, access_failed_count, lockout_end_utc FROM users;
```

**TypeScript errors in the editor that `npm run typecheck` does not report.** VS Code is
using its bundled TypeScript rather than the workspace one. Open any `.ts` file →
`Ctrl/Cmd + Shift + P` → **TypeScript: Select TypeScript Version** → **Use Workspace
Version**.

**Breakpoints in `.tsx` files show as hollow circles and never hit.** Reload the debug
session after Vite has finished its first build — the source maps do not exist until then.

---

## 8. Where to start reading

Once it runs, the shortest path to understanding the codebase:

1. `docs/architecture.md` §3 — a request, end to end
2. `src/InfraSphere.Application/Services/AuthService.cs` — the sprint's centre of gravity
3. `src/InfraSphere.Domain/Constants/Permissions.cs` — the RBAC contract
4. `src/InfraSphere.Api/Authorization/PermissionAuthorization.cs` — how a permission becomes a policy
5. `tests/InfraSphere.UnitTests/AuthServiceTests.cs` — the rules stated as expectations
