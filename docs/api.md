# InfraSphere API reference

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

---

## Sites and locations

| Method | Path | Permission | |
|---|---|---|---|
| `GET` | `/sites` | `sites.read` | Every site, active or not, ordered by code |
| `GET` | `/sites/accessible` | authenticated | The active sites in the caller's scope — what a site picker offers |
| `GET` | `/sites/{id}` | `sites.read` | |
| `POST` | `/sites` | `sites.manage` | `201`. `code` is stored upper-case and fixed once created |
| `PUT` | `/sites/{id}` | `sites.manage` | Everything but the code, plus `isActive` |
| `GET` | `/sites/{siteId}/locations` | `assets.read` | The site's location tree, ordered by path. `includeInactive` to show retired places |
| `POST` | `/sites/{siteId}/locations` | `sites.manage` | `201`. `parentLocationId` must be in the same site |
| `PUT` | `/sites/{siteId}/locations/{id}` | `sites.manage` | Type, name, area, `isActive`. Code and parent are fixed |

There is no delete for either. A site or location with history is deactivated instead.

| Code | Status | |
|---|---|---|
| `validation.site_code_already_in_use` | 409 | |
| `validation.invalid_timezone` | 400 | Not an IANA identifier the runtime can resolve |
| `validation.location_code_already_in_use` | 409 | Codes are unique within a site, not across sites |
| `site.not_found` | 404 | Also returned for a site outside the caller's scope |
| `site.location_not_found` | 404 | Also returned for a parent in another site |
| `site.location_inactive` | 400 | |

---

## Assets

Every asset endpoint is **site-scoped**. A caller sees assets at their primary site and
every site assigned to them, or everywhere if they hold `platform.global_scope`. An asset
outside that scope answers `404 asset.not_found`, exactly as if it did not exist.

| Method | Path | Permission | |
|---|---|---|---|
| `GET` | `/assets` | `assets.read` | Paged register. Query: `search`, `siteId`, `categoryId` (includes sub-categories), `locationId` (includes sub-locations), `status`, `criticality`, `includeRetired`, `page`, `pageSize`, `sortBy` (`assetTag`, `name`, `status`, `criticality`, `createdAt`, `updatedAt`), `sortDescending` |
| `GET` | `/assets/{id}` | `assets.read` | Full record, parent and components, and the `version` to send back on edit |
| `GET` | `/assets/{id}/history` | `assets.read` | Lifecycle events, newest first |
| `POST` | `/assets` | `assets.create` | `201`. `initialStatus` may be `Planned` (default) or `InService` |
| `PUT` | `/assets/{id}` | `assets.update` | The master record. `version` is required |
| `POST` | `/assets/{id}/status` | `assets.update` | `{ "status": "UnderMaintenance", "notes": "…" }`. The first move out of `Planned` is recorded as commissioning |
| `POST` | `/assets/{id}/move` | `assets.transfer` | `{ "siteId": "…", "locationId": "…" }`. Same site: a relocation. Another site: a transfer, which is audited |
| `POST` | `/assets/{id}/retire` | `assets.retire` | `{ "reason": "…" }`. A retired asset is read-only |
| `POST` | `/assets/{id}/dispose` | `assets.retire` | Terminal. Retires the asset first if it is still in service |
| `GET` | `/assets/categories` | `assets.read` | The classification tree, ordered by path. `includeInactive` to show retired categories |
| `POST` | `/assets/categories` | `assets.manage_categories` | `201`. Code and parent are fixed once created |
| `PUT` | `/assets/categories/{id}` | `assets.manage_categories` | Name, description, default criticality, expected life, `isActive` |

Site and location are not part of `PUT /assets/{id}`, and neither is status: each has its
own endpoint and its own entry in the history, and moving between sites needs its own
permission because it changes who can see the asset.

### Concurrent edits

`GET /assets/{id}` returns a `version`. Send it back on `PUT`. If someone else saved in
between, the update is refused:

```json
{ "status": 409, "code": "conflict.concurrent_update", "detail": "Someone else has changed this asset since you opened it. …" }
```

Reload and apply the change again. The version is PostgreSQL's `xmin`, so nothing has to
maintain it.

### Error codes

| Code | Status | |
|---|---|---|
| `asset.not_found` | 404 | Also returned for an asset outside the caller's scope |
| `asset.category_not_found` | 404 | |
| `site.out_of_scope` | 403 | Registering at, or transferring to, a site the caller cannot act on |
| `validation.asset_tag_already_in_use` | 409 | Tags are unique estate-wide, case-insensitively |
| `validation.barcode_already_in_use` | 409 | |
| `validation.currency_required` | 400 | `purchaseCost` was given without `currencyCode` |
| `asset.category_inactive` | 400 | An inactive category stays on assets that have it, but cannot be chosen |
| `asset.location_in_other_site` | 400 | |
| `asset.invalid_parent` | 400 / 409 | Parent at another site, retired, or one of the asset's own components; or a component being transferred without its assembly |
| `asset.has_active_components` | 409 | Retiring, disposing of or transferring an assembly whose components are still in service |
| `asset.invalid_status_transition` | 400 / 409 | Not an operational status, or already in it |
| `asset.retired` | 409 | The asset is retired or disposed of, and read-only |
| `asset.already_retired`, `asset.already_disposed` | 409 | |
| `asset.no_change` | 400 | A move to where the asset already is |
| `conflict.concurrent_update` | 409 | See above |

---

## Maintenance

Under `/maintenance`. Work orders are **site-scoped** like assets; a vendor user sees only
work assigned to their vendor.

### Work orders

| Method | Path | Permission | |
|---|---|---|---|
| `GET` | `/maintenance/work-orders` | `maintenance.read` | Paged queue. Query: `search` (title, description or `WO-000123`), `siteId`, `assetId`, `status`, `priority`, `type`, `assignedToUserId`, `assignedToMe`, `overdueOnly`, `includeClosed`, `page`, `pageSize`, `sortBy` (`number`, `dueAt`, `priority`, `status`, `createdAt`), `sortDescending` |
| `GET` | `/maintenance/work-orders/{id}` | `maintenance.read` | With checklist, log, approvals, costs, and `availableActions` — what the caller may do next |
| `POST` | `/maintenance/work-orders` | `maintenance.create` | `201`, as `Draft`. `Preventive` is refused: plans raise those |
| `PUT` | `/maintenance/work-orders/{id}` | `maintenance.create` | While `Draft` or `Approved`. `version` required; an approved estimate is fixed |
| `POST` | `/maintenance/work-orders/{id}/logs` | `maintenance.complete` | `{ "type": "Note" \| "Labour" \| "Part", … }`. A part's cost is quantity × unit cost |
| `PUT` | `/maintenance/work-orders/{id}/tasks/{taskId}` | `maintenance.complete` | `{ "isDone": true }` |
| `GET` | `/maintenance/assignees?siteId=` | `maintenance.assign` | Who can take work at the site, with their open workload |

### The state machine

Each move is its own `POST /maintenance/work-orders/{id}/<action>`, taking
`{ "notes": "…", "assigneeUserId": "…", "vendorId": "…" }` where relevant.

```
Draft ──approve──► Approved ──assign──► Assigned ──start──► InProgress ──complete──► Completed ──verify──► Verified ──close──► Closed
  │                                        ▲                 │    ▲                      │
  └──assign (estimate ≤ threshold)─────────┘            hold │    │ resume               └──reopen──► InProgress
                                                             ▼    │
                                                            OnHold
Draft ──reject──► Cancelled        Draft · Approved · Assigned · InProgress · OnHold ──cancel──► Cancelled
```

| Action | Permission | Rules |
|---|---|---|
| `approve`, `reject` | `maintenance.approve` | Recorded as an approval with the amount. `reject` needs `notes` |
| `assign` | `maintenance.assign` | A draft above `Maintenance:ApprovalThreshold` (5,000) must be approved first. The assignee must hold `maintenance.complete` and be able to act at the site. Also reassigns |
| `start`, `hold`, `resume`, `complete` | `maintenance.complete` | Only the assignee — or someone holding `maintenance.assign`. `hold` needs `notes`. `complete` needs every checklist item done, and adds a `Serviced` event to the asset's history |
| `verify`, `reopen`, `close` | `maintenance.approve` | Nobody verifies their own work. `reopen` needs `notes` |
| `cancel` | `maintenance.assign` | Needs `notes` |

| Code | Status | |
|---|---|---|
| `work_order.not_found` | 404 | Also for a work order outside the caller's scope |
| `work_order.invalid_transition` | 409 | Not a move the table allows from the current status |
| `work_order.approval_required` | 409 | |
| `work_order.invalid_assignee` | 400 | |
| `work_order.not_assignee` | 403 | |
| `work_order.self_verification` | 403 | |
| `work_order.tasks_incomplete` | 409 | |
| `work_order.not_editable` | 409 | Work has started, or the approved estimate would change |
| `validation.reason_required` | 400 | |

### Plans

| Method | Path | Permission | |
|---|---|---|---|
| `GET` | `/maintenance/plans` | `maintenance.read` | Ordered by next due date. `siteId` to filter |
| `GET` | `/maintenance/plans/{id}` | `maintenance.read` | |
| `POST` | `/maintenance/plans` | `maintenance.manage_ppm` | Exactly one of `assetId` and `categoryId`. `tasks` is the checklist, in order |
| `PUT` | `/maintenance/plans/{id}` | `maintenance.manage_ppm` | Replaces the checklist. `isActive: false` pauses the plan |
| `POST` | `/maintenance/plans/generate` | `maintenance.manage_ppm` | Raises due work now, for plans in the caller's scope |

Due work is also raised by a scheduler in the API process every
`Maintenance:SchedulerInterval` (an hour). A plan is due when its `nextDueOn`, less
`leadDays`, is on or before today **at the site**. Generation is idempotent — a unique index
on plan, asset and due date — so running it twice, or in two instances, raises each job
once. A plan that missed several due dates raises one job, for the latest.

---

## Vendors

Vendors are estate-wide. A **vendor user** — an account linked to a vendor contact — reads
their own vendor only, and sees only the work orders assigned to it.

| Method | Path | Permission | |
|---|---|---|---|
| `GET` | `/vendors` | `vendors.read` | Paged. Query: `search`, `status`, `trade`, `insuranceExpiringWithinDays` (missing, lapsed or lapsing), `sortBy` (`name`, `code`, `insuranceExpiresOn`) |
| `GET` | `/vendors/assignable` | `maintenance.assign` | Active vendors with insurance in date — the assignment picker |
| `GET` | `/vendors/{id}` | `vendors.read` | With contacts, contracts (status and renewal computed), evaluations, and whether it can take work today |
| `POST` | `/vendors` | `vendors.create` | `201`, as `Prospective` |
| `PUT` | `/vendors/{id}` | `vendors.update` | Including `status` and insurance |
| `POST` | `/vendors/{id}/contacts` | `vendors.update` | `userId` links a sign-in account. One account, one vendor |
| `PUT` · `DELETE` | `/vendors/{id}/contacts/{contactId}` | `vendors.update` | Linking and unlinking are audited |
| `POST` | `/vendors/{id}/contracts` | `vendors.manage_contracts` | `201`. `serviceLevels`: at most one `{ priority, responseMinutes, resolutionMinutes }` per priority |
| `PUT` | `/vendors/contracts/{contractId}` | `vendors.manage_contracts` | Replaces the service levels |
| `POST` | `/vendors/contracts/{contractId}/terminate` | `vendors.manage_contracts` | `{ "reason": "…" }` |
| `POST` | `/vendors/{id}/evaluations` | `vendors.evaluate` | Four 1–5 scores for a period; the period's work-order figures are stored alongside |
| `GET` | `/vendors/{id}/performance` | `vendors.read` | `from`, `to` (default: last 90 days). Assigned, completed, on time, average response and resolution |

**Assignment.** `POST /maintenance/work-orders/{id}/assign` with `vendorId` checks the vendor
every time: it must be `Active` with insurance in date, or the call is a `400
vendor.not_assignable` saying why. If the vendor has an active contract covering the site
with a service level for the job's priority, and the job has no due date, the resolution
target becomes the due date.

| Code | Status | |
|---|---|---|
| `vendor.not_found` | 404 | Also for another vendor, to a vendor user |
| `vendor.not_assignable` | 400 | Not active, no insurance on record, or insurance lapsed |
| `vendor.account_linked_elsewhere` | 409 | |
| `validation.vendor_code_already_in_use` | 409 | |
| `validation.contract_reference_already_in_use` | 409 | |
| `validation.duplicate_service_level` | 400 | |
| `validation.invalid_date_range` | 400 | |
| `contract.not_found` | 404 | |
| `contract.already_terminated` | 409 | |

---

## Helpdesk

Under `/helpdesk`. **Two audiences.** The helpdesk — anyone holding `helpdesk.assign` or
`helpdesk.resolve` — sees tickets at the sites in their scope. Everyone else sees only the
tickets they raised, at any site. A self-registered user is a requester.

| Method | Path | Permission | |
|---|---|---|---|
| `GET` | `/helpdesk/requests` | `helpdesk.read` | The queue, or the caller's own tickets. Query: `search` (title or `SR-000123`), `siteId`, `status`, `priority`, `categoryId`, `assignedToMe`, `unassigned`, `breachedOnly`, `includeClosed`, `sortBy` (`number`, `createdAt`, `priority`, `status`, `resolutionDue`) |
| `GET` | `/helpdesk/requests/{id}` | `helpdesk.read` | With the SLA clock, the conversation (internal notes only for the helpdesk), and `availableActions` |
| `POST` | `/helpdesk/requests` | `helpdesk.create` | `201`. At any active site. A requester's priority is the category default |
| `POST` | `/helpdesk/requests/{id}/comments` | `helpdesk.read` | `{ "body": "…", "isInternal": false }`. A requester's reply to a ticket waiting on them restarts the clock |
| `POST` | `/helpdesk/requests/{id}/rating` | `helpdesk.read` | The requester, once, after resolution: `{ "rating": 1–5, "comment": "…" }` |
| `POST` | `/helpdesk/requests/{id}/escalate` | `helpdesk.assign` + `maintenance.create` | Raises a work order from the ticket |
| `GET` | `/helpdesk/sites`, `/helpdesk/sites/{id}/locations` | `helpdesk.create` | Pickers for raising a ticket. Not scoped |
| `GET` | `/helpdesk/agents?siteId=` | `helpdesk.assign` | Who can take tickets at the site |

### Moves

`POST /helpdesk/requests/{id}/<action>` with `{ "notes": "…", "assigneeUserId": "…" }`.

| Action | Who | Notes |
|---|---|---|
| `assign` | `helpdesk.assign` | Assignee must hold `helpdesk.resolve` and act at the site |
| `start`, `await-requester`, `await-parts`, `resume` | `helpdesk.resolve` — the assignee, anyone if unassigned, or a dispatcher | Awaiting pauses the SLA clock |
| `resolve` | as above | `notes` required: the requester reads them |
| `reopen`, `close` | the requester, or `helpdesk.resolve` | `reopen` needs `notes` |
| `cancel` | the requester before work starts, or `helpdesk.assign` | |

Picking a ticket up (assign, start, a public reply) is the **first response**. Resolved
tickets nobody reopens are closed after `Helpdesk:AutoCloseAfter` (5 days) by a scheduler.

### Escalation

`escalate` raises a reactive work order at the ticket's site, asset and location, linked to
the ticket. **Completing that work order resolves the ticket**, with the completion notes,
in the same transaction.

### Configuration

| Method | Path | Permission | |
|---|---|---|---|
| `GET` | `/helpdesk/categories` | `helpdesk.read` | `includeInactive` |
| `POST` · `PUT` | `/helpdesk/categories`, `/helpdesk/categories/{id}` | `helpdesk.manage_sla` | |
| `GET` | `/helpdesk/sla-policies` | `helpdesk.read` | |
| `POST` · `PUT` · `DELETE` | `/helpdesk/sla-policies`, `/helpdesk/sla-policies/{id}` | `helpdesk.manage_sla` | `categoryId` null for the estate-wide default |

A ticket takes its category's policy for its priority, else the default for that
priority. The seeder provides six starter categories and a default for each priority on a
helpdesk with none.

| Code | Status | |
|---|---|---|
| `service_request.not_found` | 404 | Also for a ticket the caller may not see |
| `service_request.invalid_transition` | 409 | |
| `service_request.not_assignee` | 403 | |
| `service_request.invalid_assignee` | 400 | |
| `service_request.already_escalated` | 409 | |
| `service_request.internal_comment_not_allowed` | 403 | |
| `request_category.not_found`, `request_category.inactive` | 400 | |
| `validation.sla_policy_already_exists` | 409 | |

---

## Compliance

Under `/compliance`, site-scoped. An obligation's **status is computed** — `Compliant`,
`DueSoon` (within 30 days), `Overdue`, `NonCompliant` (failed its last check), `Inactive` —
and only an attestation moves it.

| Method | Path | Permission | |
|---|---|---|---|
| `GET` | `/compliance/obligations` | `compliance.read` | Ordered by due date. Query: `search`, `siteId`, `assetId`, `regime`, `status`, `includeInactive`, paging |
| `GET` | `/compliance/summary` | `compliance.read` | Counts by status, overall, per site and per regime |
| `GET` | `/compliance/obligations/{id}` | `compliance.read` | With every attestation, newest first |
| `POST` · `PUT` | `/compliance/obligations`, `/compliance/obligations/{id}` | `compliance.manage` | A hand-moved due date is audited with before and after |
| `POST` | `/compliance/obligations/{id}/attestations` | `compliance.attest` | `{ performedOn, outcome, evidenceReference, performedBy, notes, raiseWorkOrder }`. A pass moves the next due date one interval on from `performedOn`; a fail leaves it and marks the obligation non-compliant. `raiseWorkOrder` on a fail raises a corrective work order (needs `maintenance.create`) |
| `GET` | `/compliance/audit-trail` | `audit.read` | The platform audit trail. Query: `eventType` (prefix), `actorEmail`, `entityType`, `entityId`, `succeeded`, `fromUtc`, `toUtc`, paging |

| Code | Status | |
|---|---|---|
| `compliance.obligation_not_found` | 404 | |
| `validation.obligation_code_already_in_use` | 409 | |
| `compliance.attestation_in_future` | 400 | |

---

## Space

Under `/space`, site-scoped, built on the location tree.

| Method | Path | Permission | |
|---|---|---|---|
| `GET` | `/space/workspaces?siteId=&locationId=` | `space.read` | With who holds each one today. `locationId` includes everything beneath it |
| `GET` | `/space/workspaces/{id}` | `space.read` | |
| `POST` · `PUT` | `/space/workspaces`, `/space/workspaces/{id}` | `space.manage` | In a location at the workspace's site |
| `GET` | `/space/workspaces/{id}/allocations` | `space.read` | History, newest first |
| `POST` | `/space/workspaces/{id}/allocations` | `space.manage` | `{ userId, team, startsOn, endsOn }`. Refused beyond the workspace's capacity on overlapping dates |
| `POST` | `/space/workspaces/{id}/allocations/{allocationId}/end` | `space.manage` | `{ endsOn }`, default today |
| `POST` | `/space/occupancy` | `space.manage` | `{ locationId, observedAtUtc, occupants, source }`. A duplicate reading is refused |
| `GET` | `/space/utilisation?siteId=&from=&to=` | `space.read` | Seats, allocation and average/peak occupancy per location. Default: last 30 days |

| Code | Status | |
|---|---|---|
| `space.workspace_not_found`, `space.allocation_not_found` | 404 | |
| `validation.workspace_code_already_in_use` | 409 | |
| `space.workspace_full` | 409 | |
| `space.workspace_inactive` | 409 | |
| `validation.allocation_holder_required` | 400 | |
| `space.duplicate_reading` | 409 | |

---

## Session cookie

`login`, `register` and `refresh` set the refresh token as an httpOnly, Secure,
SameSite=Strict cookie, `infrasphere_refresh`, scoped to `/api/v1/auth`. `refresh` and
`logout` read it when the body has no token; a token in the body wins. With
`Auth:ReturnRefreshTokenInBody` off — the default outside Development and tests — the body's
`refreshToken` is empty, so no script ever holds it.
