# Asset master — tables and relationships

The data model the Assets module (Sprint 2) is built on. Seven tables, their
relationships, and the decisions behind them. The EF Core model in
`Infrastructure/Persistence/Configurations/AssetConfigurations.cs` is the source of truth,
the `AddAssetMaster` migration creates it, and [`db/schema.sql`](../db/schema.sql) carries
the same tables as readable DDL.

Sprint 2 builds the register on top: `AssetService`, `AssetCategoryService` and
`LocationService` in the Application layer, `/api/v1/assets` and
`/api/v1/sites/{id}/locations` in the API, and the asset screens. Documents and meters
have tables but no endpoints yet. See [`api.md`](api.md).

---

## 1. What it has to support

From [`ifm-module-analysis.md`](ifm-module-analysis.md): the asset is the noun every other
module is about. Work orders are performed on it, maintenance plans are scheduled against
it, vendor contracts cover it, and helpdesk tickets are raised about it. Four requirements
follow, and each one shaped a table:

| Requirement | Where it shows up |
|---|---|
| Every asset belongs to a site, and site decides who can see it | `assets.site_id`, non-null, and the composite keys in §4 |
| Assets sit in a hierarchy of places, deeper than a site | `locations` |
| Assets are classified, and maintenance is planned per class | `asset_categories` |
| Nothing is ever deleted; history is evidence | `asset_lifecycle_events`, and `RESTRICT` on every delete |

---

## 2. The tables

```mermaid
erDiagram
    sites ||--o{ locations : "contains"
    sites ||--o{ assets : "holds"
    locations ||--o{ locations : "parent of"
    locations ||--o{ assets : "houses"
    asset_categories ||--o{ asset_categories : "parent of"
    asset_categories ||--o{ assets : "classifies"
    assets ||--o{ assets : "assembly of"
    assets ||--o{ asset_lifecycle_events : "history"
    assets ||--o{ asset_documents : "evidence"
    assets ||--o{ asset_meters : "measured by"
    asset_meters ||--o{ meter_readings : "values"
    users |o--o{ asset_lifecycle_events : "performed"
    users |o--o{ asset_documents : "uploaded"
    users |o--o{ meter_readings : "recorded"

    asset_categories {
        uuid id PK
        uuid parent_category_id FK
        varchar code UK
        varchar path UK
        int depth
        smallint default_criticality
        int expected_life_months
    }
    locations {
        uuid id PK
        uuid site_id FK
        uuid parent_location_id FK
        smallint type
        varchar code
        varchar path
        int depth
    }
    assets {
        uuid id PK
        varchar asset_tag UK
        uuid category_id FK
        uuid site_id FK
        uuid location_id FK
        uuid parent_asset_id FK
        smallint status
        smallint criticality
        varchar serial_number
        numeric purchase_cost
        timestamptz retired_at_utc
        xid xmin
    }
    asset_lifecycle_events {
        bigint id PK
        uuid asset_id FK
        smallint event_type
        timestamptz occurred_at_utc
        uuid performed_by_user_id FK
        uuid from_site_id FK
        uuid to_site_id FK
        smallint from_status
        smallint to_status
        jsonb details
    }
    asset_documents {
        uuid id PK
        uuid asset_id FK
        smallint document_type
        varchar storage_key UK
        date valid_until
    }
    asset_meters {
        uuid id PK
        uuid asset_id FK
        varchar code
        varchar unit
        smallint meter_type
    }
    meter_readings {
        bigint id PK
        uuid meter_id FK
        numeric reading_value
        timestamptz read_at_utc
        smallint source
    }
```

| Table | One row is | Grows by |
|---|---|---|
| `asset_categories` | A node in the classification tree: HVAC → Chiller → Centrifugal | Rarely. Tens to low hundreds |
| `locations` | A place within a site: building, floor, zone, room | With the estate. Thousands |
| `assets` | One maintained thing | With the estate. Tens of thousands |
| `asset_lifecycle_events` | One thing that happened to an asset | Every change. The largest table over time |
| `asset_documents` | Metadata for one attached file | A few per asset |
| `asset_meters` | One measurable quantity on an asset | Zero to a few per asset |
| `meter_readings` | One value from a meter at a moment | Fastest of all if sensors feed it |

---

## 3. Relationships, and what each delete does

| From | To | Cardinality | On delete | Why |
|---|---|---|---|---|
| `assets.category_id` | `asset_categories` | many → one, required | Restrict | A category with assets is deactivated, not removed |
| `assets.site_id` | `sites` | many → one, required | Restrict | A site with assets cannot vanish |
| `assets.(location_id, site_id)` | `locations.(id, site_id)` | many → one, optional | Restrict | See §4 |
| `assets.parent_asset_id` | `assets` | many → one, optional | Restrict | A component outlives nothing: retire the parts first |
| `asset_categories.parent_category_id` | `asset_categories` | many → one, optional | Restrict | No orphaned subtrees |
| `locations.site_id` | `sites` | many → one, required | Restrict | |
| `locations.(parent_location_id, site_id)` | `locations.(id, site_id)` | many → one, optional | Restrict | See §4 |
| `asset_lifecycle_events.asset_id` | `assets` | many → one, required | Restrict | History is the reason assets are never deleted |
| `asset_lifecycle_events.from/to_site_id` | `sites` | many → one, optional | Restrict | |
| `asset_lifecycle_events.from/to_location_id` | `locations` | many → one, optional | Restrict | |
| `asset_documents.asset_id` | `assets` | many → one, required | Restrict | |
| `asset_meters.asset_id` | `assets` | many → one, required | Restrict | |
| `meter_readings.meter_id` | `asset_meters` | many → one, required | **Cascade** | The one cascade: a reading means nothing without its meter |
| `*.performed_by / uploaded_by / recorded_by_user_id` | `users` | many → one, optional | Set null | The record outlives the account |

The rule is uniform: **nothing in the asset master cascades into history.** The only way
to remove an asset is to remove everything that refers to it first, deliberately, by hand.
In the application there is no delete at all — `Asset.Retire` and `Asset.MarkDisposed` are
status changes.

---

## 4. Decisions

### Site is a column on every row, and the database checks it agrees

An asset has a `site_id` *and* a `location_id`, which looks redundant: the location already
knows its site. It is deliberate, for two reasons.

- **Scoping is one indexed column.** "Assets this user may see" is
  `WHERE site_id = ANY(...)`, on every query, without a join up the location tree. This is
  the row-level scope Sprint 2 builds, and it has to be cheap.
- **An asset may have no location.** Newly delivered, mobile, or simply not placed yet. It
  still needs a site.

Redundancy invites disagreement, so the foreign key is composite:

```sql
CONSTRAINT ak_locations_id_site_id UNIQUE (id, site_id)
CONSTRAINT fk_assets_location_same_site
    FOREIGN KEY (location_id, site_id) REFERENCES locations (id, site_id)
```

An asset registered at Phoenix cannot be placed in a Dallas room; the database refuses the
row. `locations` uses the same construction against itself, so a floor cannot sit under a
building in another site. Without this, a bug in a transfer would produce an asset visible
to one site's staff and physically located in another's — the access-control failure this
platform most needs to avoid.

A consequence worth knowing: **a transfer between sites must change `site_id` and
`location_id` in one statement**, to a location in the new site or to null.

### Two trees, stored two ways

Categories and locations are both hierarchies, and both store the parent *and* a
materialised path:

```
id   parent   code          path
1    —        HVAC          HVAC
2    1        CHILLER       HVAC/CHILLER
3    2        CENTRIFUGAL   HVAC/CHILLER/CENTRIFUGAL
```

`parent_*_id` is the truth and what the foreign key enforces. `path` is derived from it
and makes "everything under HVAC" a prefix match — `path LIKE 'HVAC/%'` — served by a
unique index, instead of a recursive query. The cost is that moving a subtree rewrites the
path of every descendant. Categories and buildings are reorganised a few times a year and
read on every page, which is the right way round for that trade.

A closure table would also work and is more correct under concurrent moves. It was not
chosen because it is a second table to keep in step for a benefit this workload does not
need.

`Asset.parent_asset_id` has **no** path. Assemblies are shallow — a chiller and its
compressors — and nothing queries "all descendants of this asset" at scale. A recursive
CTE serves the rare case.

### Status and criticality are small integers with CHECK constraints

Persisted as `smallint`, mirrored by a `CHECK (status BETWEEN 0 AND 5)`. The numbers are a
contract: a unit test pins every value so a reordering in C# fails the build rather than
reinterpreting production rows.

PostgreSQL enum types were considered and rejected. Adding a value to one is DDL that
cannot run inside a transaction on older versions, and EF Core migrations handle them
awkwardly. A lookup table per enum would be more flexible than this needs: these values
drive code paths, so a new one needs a release anyway.

**Criticality is a column, not a tag,** because it is an input to other modules: helpdesk
SLA targets and planned-maintenance frequency both read it.

### Status and its dates cannot disagree

```sql
CONSTRAINT ck_assets_retired_has_date  CHECK (status NOT IN (4, 5) OR retired_at_utc IS NOT NULL)
CONSTRAINT ck_assets_disposed_has_date CHECK ((status = 5) = (disposed_at_utc IS NOT NULL))
```

`Asset.Retire` and `Asset.MarkDisposed` keep them in step in code. The constraints are for
everything that is not that code: a data fix, an import, a future service that sets the
status property directly.

### History is its own table, append-only

`assets` holds the current state. `asset_lifecycle_events` holds how it got there:
registered, commissioned, relocated, transferred, retired. Rows are inserted and never
updated.

The before-and-after columns (`from_site_id`, `to_status`, …) are populated only for the
event types they apply to, with `details jsonb` for anything else. One wide table with
nullable columns was chosen over a table per event type because the only query is "this
asset's timeline, newest first", and that is one index scan on one table.

`actor_email` is denormalised alongside `performed_by_user_id` for the same reason as on
`audit_logs`: the foreign key goes null when the account is deleted, and a history that
has lost its actors is not evidence.

**Why not just use `audit_logs`?** It records *who called what*, platform-wide, for
security review. Lifecycle events are business facts about an asset — a commissioning
date, a transfer — that the asset screen shows and compliance reports on. They overlap in
time and nothing else.

### Meters are separate from readings

A reading of `4120.5` means nothing without knowing it is hours and that it only goes up.
`asset_meters` states the unit and type once; `meter_readings` is then a narrow, fast
table of values. `(meter_id, read_at_utc)` is unique, so an import delivered twice cannot
double-count.

`meter_type` distinguishes a **cumulative** meter (run hours: usage is the difference
between readings) from a **gauge** (temperature: each reading stands alone). Usage-based
maintenance in Sprint 3 depends on knowing which.

### Documents are metadata

`asset_documents` stores a title, a content type, a size and an opaque `storage_key`. The
bytes live in object storage. `valid_until` has a partial index over the rows that have
one, because "which certificates lapse in the next 30 days" is a compliance query that
should not scan every manual and photograph.

### Concurrent edits are refused, not merged

`assets` uses PostgreSQL's `xmin` system column as an optimistic concurrency token. If two
people open the same asset and both save, the second save fails with
`conflict.concurrent_update` (409) instead of silently overwriting the first. No column to
maintain; the database updates `xmin` on every write.

### Asset tags are unique across the estate; serial numbers are not

`asset_tag` is the label your organisation prints and sticks on the equipment, so it is
yours to keep unique, estate-wide. `serial_number` is the manufacturer's: two
manufacturers can issue the same one, and many assets have none. It is indexed for lookup
and not constrained.

---

## 5. Indexes

| Index | Serves |
|---|---|
| `ix_assets_asset_tag` (unique) | Lookup by scanning the label |
| `ix_assets_site_id_status` | The register's default view: one site, filtered by status |
| `ix_assets_category_id` | "All chillers", and the Restrict check on category delete |
| `ix_assets_location_id` | "What is in this room" |
| `ix_assets_parent_asset_id` | Components of an assembly |
| `ix_assets_serial_number` | Lookup by manufacturer serial |
| `ix_assets_barcode` (unique, partial) | Lookup by scan, where the barcode differs from the tag |
| `ix_asset_categories_path` (unique) | Subtree by prefix |
| `ix_locations_site_id_code`, `_path` (unique) | Lookup within a site; subtree by prefix |
| `ix_asset_lifecycle_events_asset_id_occurred_at_utc` | An asset's timeline, newest first |
| `ix_asset_documents_valid_until` (partial) | Expiring certificates |
| `ix_meter_readings_meter_id_read_at_utc` (unique) | Latest reading; rejects duplicates |

Every foreign key column is also indexed, so a `RESTRICT` check on delete is never a
sequential scan.

---

## 6. What Sprint 2 built on top

Each item below was listed here as Sprint 2 work; the note under it says where it landed.
Meters and documents are still schema only.

- **Row-level site scoping.** The schema makes it cheap; the mechanism — one query filter
  applied from the caller's `user_sites` and `platform.global_scope` — is not built. The
  analysis argues for building it once, because vendors and helpdesk need the same thing
  on a different column. *Built:* `SiteScope` and `SiteScopeProvider`, read from
  `user_sites` per request and applied as one predicate on `assets.site_id`.
- **Path maintenance.** `AssetCategory.BuildPath` and `Location.BuildPath` compose a path
  for one node. Rewriting descendants when a subtree moves belongs in the service that
  performs the move. *Decided:* a category's or location's parent and code are fixed at
  creation in Sprint 2, so no subtree is ever rewritten. Re-parenting is a later
  reorganisation tool.
- **Cycle prevention.** The database stops a row being its own parent. It does not stop
  A → B → A; the service that re-parents must walk up from the new parent and refuse if it
  meets the node being moved. *Built* for asset assemblies, in
  `AssetService.ValidateParentAsync`; not needed for the two trees while their parents
  are fixed.
- **Cumulative meters going backwards.** A lower reading on a cumulative meter is either a
  meter replacement or a typo. That is a judgement for the service, not a constraint.
- **Lifecycle events on every change.** The table exists; writing to it in the same
  transaction as the change is the service's job, exactly as `AuditLogger.Write` does.
  *Built:* every `AssetService` write appends its event in the same unit of work.
- **Partitioning.** `meter_readings` and `asset_lifecycle_events` grow without bound. Both
  are append-only with a timestamp, so range partitioning by month is available when the
  volume justifies it, and not before.
