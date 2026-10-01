# IFM module analysis

Output of the Sprint 1 requirement-gathering work: what each module is for, the entities it
turns on, the workflows that cross module boundaries, and what each one needs from the
identity and access-control foundation built in Sprint 1.

The permissions listed under each module **already exist** in
`Domain/Constants/Permissions.cs` and are seeded. Roles can be cut for these modules today,
before a line of their code is written — which is the point of doing this analysis in the
sprint that builds the permission catalogue.

---

## The shape of the problem

Integrated Facilities Management is integrated because the modules are not independent.
The four in scope form one loop:

```
      Helpdesk ──raises──►  Work order  ◄──generates── Maintenance (PPM schedule)
         ▲                      │                             ▲
         │                      │ performed on                │ scheduled against
      reports                   ▼                             │
      against              ┌─────────┐                        │
   ── occupant ──────────► │  ASSET  │ ◄──────────────────────┘
                           └─────────┘
                                │ serviced under
                                ▼
                            Vendor contract ──► SLA ──► measured by Helpdesk + Maintenance
```

An asset is the noun almost everything else is about. Get the asset register wrong and
every module downstream inherits the mistake, which is why Assets is Sprint 2 and
everything else follows it.

Two cross-cutting concerns fall out of the loop:

- **Site scope.** Every record above belongs to a site. A technician at Phoenix must not
  see Dallas work orders. This is why `user_sites` and `platform.global_scope` exist in
  Sprint 1 rather than being retrofitted onto a live asset register later.
- **External participants.** Vendor staff use the same platform as employees. That is what
  the `Vendor User` role is for, and why it holds neither `users.read` nor `sites.read` —
  an external contact should learn nothing about the estate's people or its footprint.

---

## Assets — *Sprint 2*

**Purpose.** The authoritative register of everything the organisation maintains: HVAC
plant, chillers, lifts, generators, fire systems, IT infrastructure, furniture. Everything
downstream references it.

The tables for this module are designed and migrated: see
[`asset-master-design.md`](asset-master-design.md). The services and endpoints are what
Sprint 2 adds.

### Core entities

| Entity | Notes |
|---|---|
| `Asset` | Tag, category, make/model, serial, location, status, criticality, parent asset |
| `AssetCategory` | Hierarchical — "HVAC → Chiller → Centrifugal" |
| `Location` | Site → building → floor → room. Deeper than `Site`, which Sprint 1 already has |
| `AssetLifecycleEvent` | Commissioned, moved, serviced, retired, disposed — append-only |
| `AssetDocument` | Manuals, warranties, certificates |
| `MeterReading` | Runtime hours, energy draw. Drives usage-based maintenance |

### Decisions this module forces

- **Hierarchy.** A chiller sits inside a plant room inside a building. Self-referencing
  parent with a materialised path is the usual answer; the alternative (a closure table) is
  more correct and much heavier to query.
- **Criticality is a first-class field**, not a tag. It drives SLA targets in Helpdesk and
  PPM frequency in Maintenance, so it has to be structured.
- **Retirement is a status, never a delete.** Work-order history, compliance evidence and
  depreciation all reference retired assets.

### Permissions (seeded)

`assets.read` · `assets.create` · `assets.update` · `assets.retire` · `assets.transfer`

`assets.transfer` is separate from `assets.update` on purpose: moving an asset between
sites changes who can see it, which is an access-control event and not an edit.

### Needs from Sprint 1

Site scoping (`user_sites`), the audit trail for lifecycle events, and `assets.*` in the
catalogue — all present.

---

## Maintenance — *Sprint 3* (built)

Built as analysed: see the Maintenance section of [`api.md`](api.md). The state machine
is the table `WorkOrder.Transitions`; PPM generation is `PpmGenerator`, run by
`PpmScheduler`.

**Purpose.** Planned preventive maintenance (PPM) and reactive work. The module the
facilities team actually lives in.

### Core entities

| Entity | Notes |
|---|---|
| `WorkOrder` | The central record: type, priority, asset, assignee, status, costs |
| `MaintenancePlan` | A PPM schedule against an asset or category |
| `MaintenanceTask` | Checklist items within a plan |
| `WorkOrderLog` | Time, parts, notes, photographs |
| `WorkOrderApproval` | Cost approval above a threshold |

### Decisions this module forces

- **The work-order state machine is the module.** Draft → Approved → Assigned → In progress
  → On hold → Completed → Verified → Closed, with `Cancelled` reachable from most states.
  Every transition needs a permission, an audit entry and a rule about who may make it.
  Modelling this explicitly rather than as a status column with ad-hoc checks is the single
  most valuable decision in Sprint 3.
- **PPM generation is a scheduled job**, not a request-time calculation. It needs to be
  idempotent: running it twice must not create two work orders for one due date.
- **Assignment targets a technician *or* a vendor.** Both are `User` rows — one internal,
  one with the `Vendor User` role. That is why external contacts are modelled as users in
  Sprint 1 rather than as a separate table.
- **Site-local time matters.** A maintenance window of "02:00 Sunday" is site time. This is
  why `sites.timezone_id` is required in the Sprint 1 schema.

### Permissions (seeded)

`maintenance.read` · `maintenance.create` · `maintenance.assign` · `maintenance.complete`
· `maintenance.approve` · `maintenance.manage_ppm`

`complete` and `approve` are deliberately distinct: the technician who did the work is not
the person who signs off its cost.

### Needs from Sprint 1

Role separation between Technician, Supervisor and Vendor User; the audit trail for state
transitions; site scoping for assignment.

---

## Vendors — *Sprint 4* (built)

Built as analysed, with vendor documents left for the file-storage work: see the Vendors
section of [`api.md`](api.md). Vendor scoping is `VendorAccess`; the assignment check is
`Vendor.CanTakeWork`.

**Purpose.** Who does the work the in-house team does not, what they are contracted to do,
and whether they are doing it.

### Core entities

| Entity | Notes |
|---|---|
| `Vendor` | Company, category, status, insurance and certification expiry |
| `VendorContact` | People, some of whom hold `Vendor User` accounts |
| `Contract` | Scope, term, value, renewal date |
| `ServiceLevelAgreement` | Response and resolution targets by priority |
| `VendorEvaluation` | Periodic scoring: quality, timeliness, cost, safety |
| `VendorDocument` | Insurance certificates, licences, method statements |

### Decisions this module forces

- **Vendor users see only their own work.** This is the sharpest access-control requirement
  in the platform, and it is *not* expressible as a permission alone — it needs a filter
  on `vendor_id` at the query level. Sprint 1's site scoping is the precedent; vendor
  scoping is the same pattern with a different column.
- **Compliance expiry is a scheduled concern.** An expired insurance certificate should
  block assignment, which means the check belongs in the assignment path and not only on a
  dashboard.
- **Evaluation data comes from other modules.** SLA attainment is computed from Helpdesk
  and Maintenance timestamps, not typed in.

### Permissions (seeded)

`vendors.read` · `vendors.create` · `vendors.update` · `vendors.manage_contracts` ·
`vendors.evaluate`

### Needs from Sprint 1

The `Vendor User` role with a deliberately narrow permission set; user accounts for
external parties; the audit trail for contract changes.

---

## Helpdesk — *Sprint 5* (built)

Built as analysed, with attachments left for the file-storage work: see the Helpdesk
section of [`api.md`](api.md). The pausing clock is on `ServiceRequest`; escalation's
return path is `IServiceRequestLink`.

**Purpose.** How everyone else in the organisation reaches facilities. Highest request
volume, widest audience, lowest tolerance for friction.

### Core entities

| Entity | Notes |
|---|---|
| `ServiceRequest` | Ticket: category, location, description, requester, priority, status |
| `RequestCategory` | Drives routing and default SLA |
| `SlaPolicy` | Response and resolution targets by category and priority |
| `RequestComment` | Threaded, with internal-only notes |
| `RequestAttachment` | Photographs, overwhelmingly from phones |
| `SatisfactionSurvey` | Post-resolution feedback |

### Decisions this module forces

- **Requesters see only their own tickets.** Another row-level scope, on `requester_id`
  this time. Three modules now need row-level filtering (site, vendor, requester), which
  argues for building it as one mechanism in Sprint 2 rather than three times.
- **The SLA clock must pause.** "Awaiting requester" and "awaiting parts" cannot count
  against resolution time, so elapsed time is a computed sum of active intervals rather
  than `now - created`.
- **Tickets escalate into work orders.** A "no heating in room 214" ticket becomes a work
  order against the AHU serving that zone. The link must be bidirectional: closing the work
  order resolves the ticket.
- **Mobile-first.** Most requests are raised on a phone, standing in front of the problem.

### Permissions (seeded)

`helpdesk.read` · `helpdesk.create` · `helpdesk.assign` · `helpdesk.resolve` ·
`helpdesk.manage_sla`

`Requester` holds only `create` and `read` — which is exactly the role a self-registered
user gets in Sprint 1.

### Needs from Sprint 1

Self-registration (an employee raising their first ticket should not need an
administrator); the `Requester` role; site scoping for routing.

---

## Compliance and Space — *Sprints 6–7* (built)

Built: obligations with computed status and append-only evidence, a summary and the audit
trail viewer; workspaces, allocations, occupancy and utilisation. See [`api.md`](api.md).

Out of scope for the detailed analysis, but their permissions are seeded so roles can be
cut now.

**Compliance** — statutory obligations (fire, lifts, pressure systems, legionella),
evidence, attestations, and the audit trail. It reads `audit_logs`, which is why that table
is append-only and why `actor_email` is denormalised: an audit trail that loses its actor
when an employee leaves is not evidence.
`compliance.read` · `compliance.manage` · `compliance.attest`

**Space** — floor plans, occupancy, desk allocation, utilisation. Depends on the `Location`
hierarchy that Assets introduces.
`space.read` · `space.manage`

---

## Role matrix

Seeded in Sprint 1, verified by test. Read it as *what this person's day looks like*.

| Role | Assets | Maintenance | Vendors | Helpdesk | Compliance | Space | Admin |
|---|---|---|---|---|---|---|---|
| System Administrator | full | full | full | full | full | full | full |
| Facility Manager | full | full | read, contracts, evaluate | read, assign, resolve | read, manage | read, manage | read users, manage sites |
| Maintenance Supervisor | read, update | full | read | read, assign | — | — | — |
| Technician | read, update | read, complete | — | read | — | — | — |
| Vendor Coordinator | — | read, assign | full | — | read | — | — |
| Vendor User | — | read, complete | read | — | — | — | — |
| Helpdesk Agent | read | read, create | — | full | — | — | — |
| Requester | — | — | — | create, read | — | — | — |
| Compliance Officer | read | read | read | — | full | — | audit |
| Read Only Auditor | read | read | read | read | read | read | audit |

Two things this matrix is meant to make obvious:

- **Vendor User is the narrowest role with the widest blast radius.** It is the only one
  held by people outside the organisation. Its row is short deliberately.
- **Read Only Auditor holds nothing but `.read` permissions** — asserted by a test, so it
  stays true.

---

## Sprint sequence

| Sprint | Scope | Blocked by |
|---|---|---|
| **1** | Identity, authentication, RBAC, project foundation | — |
| 2 | Assets, locations, and one row-level scoping mechanism | 1 |
| 3 | Maintenance: work orders, the state machine, PPM | 2 |
| 4 | Vendors, contracts, SLA definitions | 2, 3 |
| 5 | Helpdesk, SLA clocks, escalation into work orders | 3, 4 |
| 6 | Compliance obligations and evidence | 2, 3 |
| 7 | Space and utilisation | 2 |

The ordering is dictated by the loop at the top of this document: Assets is the noun,
Maintenance is the verb, Vendors supplies the actors, and Helpdesk is the front door that
needs all three to be useful.
