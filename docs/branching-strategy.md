# Branching strategy

Trunk-based development with short-lived feature branches and a `develop` integration
branch. Chosen because InfraSphere ships on a sprint cadence to an estate that cannot take
a mid-sprint schema change — not because it is the default.

---

## Branches

| Branch | Lives | Deploys to | Protected |
|---|---|---|---|
| `main` | forever | Production | yes |
| `develop` | forever | Staging, on every merge | yes |
| `feature/*` | days | — | no |
| `bugfix/*` | days | — | no |
| `release/*` | days | UAT | yes |
| `hotfix/*` | hours | Production | yes |

```
main      ────●────────────────────●──────────●───────►
               \                  /          / (hotfix)
release/1.1     \            ●───●──────────●
                  \         /
develop   ──●──●───●───●───●────────●───●───●─────────►
             \     /     \         /     \ /
feature/…     ●───●       ●───────●       ●
```

**Why not pure trunk-based?** Nothing here deploys continuously. A facilities platform
that reaches production once a sprint gains little from a permanently releasable trunk and
loses the ability to stabilise a release while the next sprint's work continues.

**Why not full GitFlow?** No long-lived support branches per version, and features go
straight to `develop` rather than through an integration branch of their own. That
machinery costs more than it returns at this size.

---

## Naming

```
<type>/<ticket>-<short-description>
```

| Type | For | Example |
|---|---|---|
| `feature/` | New capability | `feature/IS-142-work-order-state-machine` |
| `bugfix/` | Defect found before release | `bugfix/IS-158-lockout-not-clearing` |
| `hotfix/` | Defect in production | `hotfix/IS-160-refresh-token-rotation` |
| `release/` | Stabilising a version | `release/1.2.0` |
| `chore/` | Tooling, dependencies, docs | `chore/IS-149-bump-npgsql` |
| `spike/` | Timeboxed investigation, never merged | `spike/IS-151-argon2-benchmark` |

Lowercase, hyphens, no underscores. The ticket number is not optional — it is what ties a
commit to the requirement it came from six months later.

---

## Commits

[Conventional Commits](https://www.conventionalcommits.org):

```
<type>(<scope>): <subject>

<body — why, not what>

Refs: IS-142
```

Types: `feat`, `fix`, `refactor`, `perf`, `test`, `docs`, `chore`, `build`, `ci`.
Scopes: `auth`, `users`, `roles`, `assets`, `maintenance`, `vendors`, `helpdesk`, `api`,
`web`, `db`, `infra`.

```
feat(auth): detect refresh token reuse and revoke all sessions

Presenting an already-rotated refresh token means the value leaked, and
there is no way to tell the thief from the legitimate client. Revoking
every session for that user costs one re-authentication and closes the
window; the alternative leaves both parties with a working session.

Refs: IS-118
```

The subject line is imperative and under 72 characters. The body explains *why* — the diff
already shows what.

---

## The loop

1. Branch from `develop`.
2. Commit as you go; rebase on `develop` rather than merging it in, so the branch stays a
   clean sequence of changes.
3. Open a pull request into `develop`. Draft is fine while CI runs.
4. Squash-merge once approved. One feature, one commit on `develop`.
5. Delete the branch.

**Rebase before you push, merge to integrate.** Rebasing a branch nobody else has pulled
keeps history readable. Never rebase `develop`, `main` or a `release/*`.

### Pull requests

Every PR needs a description of what changed and why, one approving review, green CI, and
no unresolved conversations. Keep them under roughly 400 changed lines — beyond that,
review quality falls off sharply and approvals become rubber stamps.

Author's checklist:

- [ ] Tests cover the new behaviour, including the failure cases
- [ ] An EF Core model change has a migration, and `db/schema.sql` matches
- [ ] A new permission is in `Permissions.cs`, granted to the right roles, and mirrored in `frontend/src/auth/permissions.ts` if the UI needs it
- [ ] No secret, connection string or signing key in the diff
- [ ] `README.md` or `docs/` updated if behaviour or configuration changed

### Branch protection

`main` and `develop` both require a passing CI run, one approval, linear history, and no
force pushes or deletions. `main` additionally requires that the branch be up to date
before merging.

---

## Releasing

```bash
git switch develop && git pull
git switch -c release/1.2.0

# bump versions, update CHANGELOG.md, deploy to UAT
# only bugfixes land on this branch — no new features

git switch main && git merge --no-ff release/1.2.0
git tag -a v1.2.0 -m "Release 1.2.0"
git push origin main --tags

# and back, so the fixes are not lost
git switch develop && git merge --no-ff release/1.2.0
git branch -d release/1.2.0
```

Semantic versioning. For a platform with no public API, read it as: **major** — a breaking
API change or a migration that cannot be rolled back; **minor** — a new module or feature;
**patch** — fixes only.

### Hotfixes

Branch from `main`, fix, merge to `main` *and* `develop`, tag a patch version. Merging back
into `develop` is the step people forget, and forgetting it means the next release
reintroduces the bug.

---

## Database migrations

Migrations are the one thing here that cannot be reverted by reverting a commit.

- **One migration per PR**, named for what it does: `AddWorkOrderStateMachine`.
- **Additive first.** To remove a column: stop writing it, deploy; drop it in a later
  release. A single deployment that drops a column breaks every instance still running the
  previous build.
- **Never edit a migration that has been applied anywhere but your own machine.** Write a
  new one.
- **Two people rename the same table on two branches and you have a merge conflict in the
  model snapshot.** Regenerate rather than hand-resolving it: delete your migration, rebase,
  re-run `dotnet ef migrations add`.

CI enforces two of these: a build whose model has pending changes with no migration fails,
and so does one whose migrations do not apply cleanly to an empty database.
