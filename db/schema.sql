-- =====================================================================
--  InfraSphere — Integrated Facilities Management Platform
--  Sprint 1: Identity, Authentication & Role-Based Access Control
--  Sprint 2 foundation: the asset master
--  Sprint 3: maintenance — work orders and planned maintenance
--  Sprint 4: vendors, contracts, SLAs and evaluations
--  Sprint 5: helpdesk — service requests, SLA policies, escalation
--  Sprints 6–7: compliance obligations and evidence; space and utilisation
--
--  Reference DDL for the PostgreSQL schema produced by the EF Core model
--  in src/InfraSphere.Infrastructure/Persistence.
--
--  This file is the human-readable contract for the schema. The runtime
--  source of truth is EF Core Migrations:
--      Persistence/Migrations/*_InitialCreate.cs
--      Persistence/Migrations/*_AddAssetMaster.cs
--      Persistence/Migrations/*_AddMaintenance.cs
--      Persistence/Migrations/*_AddVendors.cs
--      Persistence/Migrations/*_AddHelpdeskComplianceAndSpace.cs
--  applied with: dotnet ef database update
--  Keep this file in step with the model when the schema changes.
--
--  Target: PostgreSQL 14+
-- =====================================================================

BEGIN;

CREATE EXTENSION IF NOT EXISTS "uuid-ossp";

-- ---------------------------------------------------------------------
-- sites
-- A physical location under management: building, campus, plant, floor.
-- Every asset, work order, vendor contract and ticket is ultimately
-- scoped to a site, so it is the primary access-control boundary
-- alongside role.
-- ---------------------------------------------------------------------
CREATE TABLE sites (
    id                  uuid            PRIMARY KEY DEFAULT uuid_generate_v4(),
    code                varchar(32)     NOT NULL,
    name                varchar(200)    NOT NULL,
    address_line1       varchar(200)    NULL,
    address_line2       varchar(200)    NULL,
    city                varchar(100)    NULL,
    state               varchar(100)    NULL,
    postal_code         varchar(20)     NULL,
    country             varchar(100)    NULL,
    timezone_id         varchar(64)     NOT NULL DEFAULT 'UTC',
    gross_area_sqft     numeric(18,2)   NULL,
    is_active           boolean         NOT NULL DEFAULT TRUE,
    created_at_utc      timestamptz     NOT NULL DEFAULT now(),
    updated_at_utc      timestamptz     NULL,
    CONSTRAINT ck_sites_gross_area_non_negative
        CHECK (gross_area_sqft IS NULL OR gross_area_sqft >= 0)
);

CREATE UNIQUE INDEX ix_sites_code ON sites (code);
CREATE INDEX ix_sites_is_active ON sites (is_active);

-- ---------------------------------------------------------------------
-- users
-- Local identity store. Passwords are never stored in the clear: the
-- password_hash column holds a versioned, self-describing PBKDF2 blob
-- (see Infrastructure/Identity/Pbkdf2PasswordHasher.cs) so the work
-- factor can be raised later without invalidating existing accounts.
-- ---------------------------------------------------------------------
CREATE TABLE users (
    id                      uuid            PRIMARY KEY DEFAULT uuid_generate_v4(),
    email                   varchar(256)    NOT NULL,
    normalized_email        varchar(256)    NOT NULL,
    email_confirmed         boolean         NOT NULL DEFAULT FALSE,
    password_hash           varchar(512)    NOT NULL,
    security_stamp          uuid            NOT NULL DEFAULT uuid_generate_v4(),
    first_name              varchar(100)    NOT NULL,
    last_name               varchar(100)    NOT NULL,
    phone_number            varchar(32)     NULL,
    job_title               varchar(150)    NULL,
    employee_number         varchar(64)     NULL,
    primary_site_id         uuid            NULL,
    status                  smallint        NOT NULL DEFAULT 1,  -- UserStatus enum
    access_failed_count     integer         NOT NULL DEFAULT 0,
    lockout_end_utc         timestamptz     NULL,
    last_login_at_utc       timestamptz     NULL,
    password_changed_at_utc timestamptz     NULL,
    created_at_utc          timestamptz     NOT NULL DEFAULT now(),
    updated_at_utc          timestamptz     NULL,
    CONSTRAINT fk_users_primary_site
        FOREIGN KEY (primary_site_id) REFERENCES sites (id) ON DELETE SET NULL,
    CONSTRAINT ck_users_access_failed_count_non_negative
        CHECK (access_failed_count >= 0),
    CONSTRAINT ck_users_status_range
        CHECK (status BETWEEN 0 AND 3)
);

CREATE UNIQUE INDEX ix_users_normalized_email ON users (normalized_email);
CREATE INDEX ix_users_primary_site_id ON users (primary_site_id);
CREATE INDEX ix_users_status ON users (status);
CREATE UNIQUE INDEX ix_users_employee_number
    ON users (employee_number) WHERE employee_number IS NOT NULL;

-- ---------------------------------------------------------------------
-- roles
-- Coarse-grained job function. Roles carry no authority themselves —
-- all authority is expressed as the set of permissions granted to the
-- role, so the API never checks a role name to make a decision.
-- ---------------------------------------------------------------------
CREATE TABLE roles (
    id                  uuid            PRIMARY KEY DEFAULT uuid_generate_v4(),
    name                varchar(100)    NOT NULL,
    normalized_name     varchar(100)    NOT NULL,
    description         varchar(400)    NULL,
    is_system_role      boolean         NOT NULL DEFAULT FALSE,
    created_at_utc      timestamptz     NOT NULL DEFAULT now(),
    updated_at_utc      timestamptz     NULL
);

CREATE UNIQUE INDEX ix_roles_normalized_name ON roles (normalized_name);

-- ---------------------------------------------------------------------
-- permissions
-- Fine-grained, module-scoped capability, named "<module>.<action>".
-- This table is reference data owned by the application: it is
-- reconciled from Domain/Constants/Permissions.cs at startup rather
-- than edited by hand, so code and database cannot drift.
-- ---------------------------------------------------------------------
CREATE TABLE permissions (
    id                  uuid            PRIMARY KEY DEFAULT uuid_generate_v4(),
    name                varchar(150)    NOT NULL,
    module              varchar(60)     NOT NULL,
    description         varchar(400)    NULL,
    created_at_utc      timestamptz     NOT NULL DEFAULT now()
);

CREATE UNIQUE INDEX ix_permissions_name ON permissions (name);
CREATE INDEX ix_permissions_module ON permissions (module);

-- ---------------------------------------------------------------------
-- role_permissions  (roles <-> permissions)
-- ---------------------------------------------------------------------
CREATE TABLE role_permissions (
    role_id             uuid            NOT NULL,
    permission_id       uuid            NOT NULL,
    granted_at_utc      timestamptz     NOT NULL DEFAULT now(),
    CONSTRAINT pk_role_permissions PRIMARY KEY (role_id, permission_id),
    CONSTRAINT fk_role_permissions_role
        FOREIGN KEY (role_id) REFERENCES roles (id) ON DELETE CASCADE,
    CONSTRAINT fk_role_permissions_permission
        FOREIGN KEY (permission_id) REFERENCES permissions (id) ON DELETE CASCADE
);

CREATE INDEX ix_role_permissions_permission_id ON role_permissions (permission_id);

-- ---------------------------------------------------------------------
-- user_roles  (users <-> roles)
-- ---------------------------------------------------------------------
CREATE TABLE user_roles (
    user_id             uuid            NOT NULL,
    role_id             uuid            NOT NULL,
    assigned_at_utc     timestamptz     NOT NULL DEFAULT now(),
    assigned_by_user_id uuid            NULL,
    CONSTRAINT pk_user_roles PRIMARY KEY (user_id, role_id),
    CONSTRAINT fk_user_roles_user
        FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
    CONSTRAINT fk_user_roles_role
        FOREIGN KEY (role_id) REFERENCES roles (id) ON DELETE CASCADE,
    CONSTRAINT fk_user_roles_assigned_by
        FOREIGN KEY (assigned_by_user_id) REFERENCES users (id) ON DELETE SET NULL
);

CREATE INDEX ix_user_roles_role_id ON user_roles (role_id);

-- ---------------------------------------------------------------------
-- user_sites
-- Which sites a user may act on. A user with no rows here is scoped to
-- their primary site only; a user granted the "global scope" permission
-- bypasses this table entirely.
-- ---------------------------------------------------------------------
CREATE TABLE user_sites (
    user_id             uuid            NOT NULL,
    site_id             uuid            NOT NULL,
    assigned_at_utc     timestamptz     NOT NULL DEFAULT now(),
    CONSTRAINT pk_user_sites PRIMARY KEY (user_id, site_id),
    CONSTRAINT fk_user_sites_user
        FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
    CONSTRAINT fk_user_sites_site
        FOREIGN KEY (site_id) REFERENCES sites (id) ON DELETE CASCADE
);

CREATE INDEX ix_user_sites_site_id ON user_sites (site_id);

-- ---------------------------------------------------------------------
-- refresh_tokens
-- Only a SHA-256 hash of the token is stored, so a database disclosure
-- does not yield usable tokens. Rotation is recorded via
-- replaced_by_token_hash, which makes reuse of a rotated token
-- detectable and lets the whole descendant chain be revoked at once.
-- ---------------------------------------------------------------------
CREATE TABLE refresh_tokens (
    id                      uuid            PRIMARY KEY DEFAULT uuid_generate_v4(),
    user_id                 uuid            NOT NULL,
    token_hash              varchar(128)    NOT NULL,
    expires_at_utc          timestamptz     NOT NULL,
    created_at_utc          timestamptz     NOT NULL DEFAULT now(),
    created_by_ip           varchar(64)     NULL,
    revoked_at_utc          timestamptz     NULL,
    revoked_by_ip           varchar(64)     NULL,
    revocation_reason       varchar(200)    NULL,
    replaced_by_token_hash  varchar(128)    NULL,
    CONSTRAINT fk_refresh_tokens_user
        FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE
);

CREATE UNIQUE INDEX ix_refresh_tokens_token_hash ON refresh_tokens (token_hash);
CREATE INDEX ix_refresh_tokens_user_id ON refresh_tokens (user_id);
CREATE INDEX ix_refresh_tokens_expires_at_utc ON refresh_tokens (expires_at_utc);

-- ---------------------------------------------------------------------
-- password_reset_tokens
-- Same hash-at-rest rule as refresh tokens. Single-use: consumed_at_utc
-- is stamped inside the same transaction that changes the password.
-- ---------------------------------------------------------------------
CREATE TABLE password_reset_tokens (
    id                  uuid            PRIMARY KEY DEFAULT uuid_generate_v4(),
    user_id             uuid            NOT NULL,
    token_hash          varchar(128)    NOT NULL,
    expires_at_utc      timestamptz     NOT NULL,
    consumed_at_utc     timestamptz     NULL,
    created_at_utc      timestamptz     NOT NULL DEFAULT now(),
    requested_by_ip     varchar(64)     NULL,
    CONSTRAINT fk_password_reset_tokens_user
        FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE
);

CREATE UNIQUE INDEX ix_password_reset_tokens_token_hash ON password_reset_tokens (token_hash);
CREATE INDEX ix_password_reset_tokens_user_id ON password_reset_tokens (user_id);

-- ---------------------------------------------------------------------
-- audit_logs
-- Append-only trail. The compliance module reads this table, so nothing
-- in the application updates or deletes a row once written.
-- ---------------------------------------------------------------------
CREATE TABLE audit_logs (
    id                  bigint          GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    occurred_at_utc     timestamptz     NOT NULL DEFAULT now(),
    user_id             uuid            NULL,
    actor_email         varchar(256)    NULL,
    event_type          varchar(100)    NOT NULL,
    entity_type         varchar(100)    NULL,
    entity_id           varchar(100)    NULL,
    succeeded           boolean         NOT NULL DEFAULT TRUE,
    ip_address          varchar(64)     NULL,
    user_agent          varchar(400)    NULL,
    details             jsonb           NULL,
    CONSTRAINT fk_audit_logs_user
        FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE SET NULL
);

CREATE INDEX ix_audit_logs_occurred_at_utc ON audit_logs (occurred_at_utc DESC);
CREATE INDEX ix_audit_logs_user_id ON audit_logs (user_id);
CREATE INDEX ix_audit_logs_event_type ON audit_logs (event_type);
CREATE INDEX ix_audit_logs_entity ON audit_logs (entity_type, entity_id);

COMMIT;

-- =====================================================================
--  Reference data
--  Mirrors Infrastructure/Persistence/Seed/DatabaseSeeder.cs. Written as
--  idempotent upserts so it is safe to re-run against a live database.
-- =====================================================================

BEGIN;

INSERT INTO permissions (name, module, description) VALUES
    -- Platform administration
    ('platform.global_scope',       'Platform',    'Act across every site, bypassing site scoping'),
    ('users.read',                  'Platform',    'View user accounts'),
    ('users.create',                'Platform',    'Create user accounts'),
    ('users.update',                'Platform',    'Edit user accounts'),
    ('users.deactivate',            'Platform',    'Deactivate or reactivate user accounts'),
    ('users.assign_roles',          'Platform',    'Assign and remove roles on a user'),
    ('roles.read',                  'Platform',    'View roles and their permissions'),
    ('roles.manage',                'Platform',    'Create, edit and delete roles'),
    ('roles.manage_permissions',    'Platform',    'Change the permissions granted to a role'),
    ('sites.read',                  'Platform',    'View sites'),
    ('sites.manage',                'Platform',    'Create and edit sites'),
    ('audit.read',                  'Platform',    'Read the audit trail'),

    -- Assets
    ('assets.read',                 'Assets',      'View the asset register'),
    ('assets.create',               'Assets',      'Register new assets'),
    ('assets.update',               'Assets',      'Edit asset records'),
    ('assets.retire',               'Assets',      'Retire or dispose of an asset'),
    ('assets.transfer',             'Assets',      'Move an asset between sites or locations'),

    -- Maintenance
    ('maintenance.read',            'Maintenance', 'View work orders and maintenance plans'),
    ('maintenance.create',          'Maintenance', 'Raise work orders'),
    ('maintenance.assign',          'Maintenance', 'Assign work orders to technicians or vendors'),
    ('maintenance.complete',        'Maintenance', 'Close out work orders'),
    ('maintenance.approve',         'Maintenance', 'Approve work orders and their costs'),
    ('maintenance.manage_ppm',      'Maintenance', 'Define planned preventive maintenance schedules'),

    -- Vendors
    ('vendors.read',                'Vendors',     'View vendors and contracts'),
    ('vendors.create',              'Vendors',     'Onboard a vendor'),
    ('vendors.update',              'Vendors',     'Edit vendor records'),
    ('vendors.manage_contracts',    'Vendors',     'Create and amend vendor contracts and SLAs'),
    ('vendors.evaluate',            'Vendors',     'Record vendor performance evaluations'),

    -- Helpdesk
    ('helpdesk.read',               'Helpdesk',    'View service requests'),
    ('helpdesk.create',             'Helpdesk',    'Raise a service request'),
    ('helpdesk.assign',             'Helpdesk',    'Triage and assign service requests'),
    ('helpdesk.resolve',            'Helpdesk',    'Resolve and close service requests'),
    ('helpdesk.manage_sla',         'Helpdesk',    'Configure helpdesk SLA policies'),

    -- Compliance
    ('compliance.read',             'Compliance',  'View compliance obligations and evidence'),
    ('compliance.manage',           'Compliance',  'Manage compliance obligations'),
    ('compliance.attest',           'Compliance',  'Submit compliance attestations'),

    -- Space
    ('space.read',                  'Space',       'View floor plans and occupancy'),
    ('space.manage',                'Space',       'Manage space allocation and occupancy')
ON CONFLICT (name) DO UPDATE
    SET module = EXCLUDED.module,
        description = EXCLUDED.description;

INSERT INTO roles (name, normalized_name, description, is_system_role) VALUES
    ('System Administrator',   'SYSTEM ADMINISTRATOR',   'Full control of the platform, including users, roles and configuration', TRUE),
    ('Facility Manager',       'FACILITY MANAGER',       'Owns one or more sites end to end across every operational module',      TRUE),
    ('Maintenance Supervisor', 'MAINTENANCE SUPERVISOR', 'Plans, assigns and approves maintenance work',                          TRUE),
    ('Technician',             'TECHNICIAN',             'Executes assigned work orders and updates asset records',               TRUE),
    ('Vendor Coordinator',     'VENDOR COORDINATOR',     'Manages vendor onboarding, contracts and performance',                  TRUE),
    ('Vendor User',            'VENDOR USER',            'External vendor contact with access limited to their own work',         TRUE),
    ('Helpdesk Agent',         'HELPDESK AGENT',         'Triages, assigns and resolves service requests',                        TRUE),
    ('Requester',              'REQUESTER',              'Employee who raises service requests and tracks their own tickets',     TRUE),
    ('Compliance Officer',     'COMPLIANCE OFFICER',     'Owns compliance obligations, evidence and attestations',                TRUE),
    ('Read Only Auditor',      'READ ONLY AUDITOR',      'Read-only access across modules for audit purposes',                    TRUE)
ON CONFLICT (normalized_name) DO UPDATE
    SET name = EXCLUDED.name,
        description = EXCLUDED.description,
        is_system_role = EXCLUDED.is_system_role;

-- Role -> permission grants, expressed as (role, permission) name pairs.
WITH grants (role_name, permission_name) AS (
    VALUES
        -- System Administrator: everything (expanded below by cross join)

        -- Facility Manager
        ('Facility Manager', 'platform.global_scope'),
        ('Facility Manager', 'users.read'),
        ('Facility Manager', 'sites.read'),
        ('Facility Manager', 'sites.manage'),
        ('Facility Manager', 'audit.read'),
        ('Facility Manager', 'assets.read'),
        ('Facility Manager', 'assets.create'),
        ('Facility Manager', 'assets.update'),
        ('Facility Manager', 'assets.retire'),
        ('Facility Manager', 'assets.transfer'),
        ('Facility Manager', 'maintenance.read'),
        ('Facility Manager', 'maintenance.create'),
        ('Facility Manager', 'maintenance.assign'),
        ('Facility Manager', 'maintenance.complete'),
        ('Facility Manager', 'maintenance.approve'),
        ('Facility Manager', 'maintenance.manage_ppm'),
        ('Facility Manager', 'vendors.read'),
        ('Facility Manager', 'vendors.manage_contracts'),
        ('Facility Manager', 'vendors.evaluate'),
        ('Facility Manager', 'helpdesk.read'),
        ('Facility Manager', 'helpdesk.assign'),
        ('Facility Manager', 'helpdesk.resolve'),
        ('Facility Manager', 'compliance.read'),
        ('Facility Manager', 'compliance.manage'),
        ('Facility Manager', 'space.read'),
        ('Facility Manager', 'space.manage'),

        -- Maintenance Supervisor
        ('Maintenance Supervisor', 'assets.read'),
        ('Maintenance Supervisor', 'assets.update'),
        ('Maintenance Supervisor', 'maintenance.read'),
        ('Maintenance Supervisor', 'maintenance.create'),
        ('Maintenance Supervisor', 'maintenance.assign'),
        ('Maintenance Supervisor', 'maintenance.complete'),
        ('Maintenance Supervisor', 'maintenance.approve'),
        ('Maintenance Supervisor', 'maintenance.manage_ppm'),
        ('Maintenance Supervisor', 'vendors.read'),
        ('Maintenance Supervisor', 'helpdesk.read'),
        ('Maintenance Supervisor', 'helpdesk.assign'),

        -- Technician
        ('Technician', 'assets.read'),
        ('Technician', 'assets.update'),
        ('Technician', 'maintenance.read'),
        ('Technician', 'maintenance.complete'),
        ('Technician', 'helpdesk.read'),

        -- Vendor Coordinator
        ('Vendor Coordinator', 'vendors.read'),
        ('Vendor Coordinator', 'vendors.create'),
        ('Vendor Coordinator', 'vendors.update'),
        ('Vendor Coordinator', 'vendors.manage_contracts'),
        ('Vendor Coordinator', 'vendors.evaluate'),
        ('Vendor Coordinator', 'maintenance.read'),
        ('Vendor Coordinator', 'maintenance.assign'),
        ('Vendor Coordinator', 'compliance.read'),

        -- Vendor User
        ('Vendor User', 'maintenance.read'),
        ('Vendor User', 'maintenance.complete'),
        ('Vendor User', 'vendors.read'),

        -- Helpdesk Agent
        ('Helpdesk Agent', 'helpdesk.read'),
        ('Helpdesk Agent', 'helpdesk.create'),
        ('Helpdesk Agent', 'helpdesk.assign'),
        ('Helpdesk Agent', 'helpdesk.resolve'),
        ('Helpdesk Agent', 'assets.read'),
        ('Helpdesk Agent', 'maintenance.read'),
        ('Helpdesk Agent', 'maintenance.create'),

        -- Requester
        ('Requester', 'helpdesk.create'),
        ('Requester', 'helpdesk.read'),

        -- Compliance Officer
        ('Compliance Officer', 'compliance.read'),
        ('Compliance Officer', 'compliance.manage'),
        ('Compliance Officer', 'compliance.attest'),
        ('Compliance Officer', 'assets.read'),
        ('Compliance Officer', 'maintenance.read'),
        ('Compliance Officer', 'vendors.read'),
        ('Compliance Officer', 'audit.read'),

        -- Read Only Auditor
        ('Read Only Auditor', 'assets.read'),
        ('Read Only Auditor', 'maintenance.read'),
        ('Read Only Auditor', 'vendors.read'),
        ('Read Only Auditor', 'helpdesk.read'),
        ('Read Only Auditor', 'compliance.read'),
        ('Read Only Auditor', 'space.read'),
        ('Read Only Auditor', 'sites.read'),
        ('Read Only Auditor', 'audit.read')
)
INSERT INTO role_permissions (role_id, permission_id)
SELECT r.id, p.id
FROM grants g
JOIN roles r ON r.name = g.role_name
JOIN permissions p ON p.name = g.permission_name
ON CONFLICT (role_id, permission_id) DO NOTHING;

-- System Administrator holds every permission.
INSERT INTO role_permissions (role_id, permission_id)
SELECT r.id, p.id
FROM roles r
CROSS JOIN permissions p
WHERE r.name = 'System Administrator'
ON CONFLICT (role_id, permission_id) DO NOTHING;

COMMIT;

-- =====================================================================
--  Sprint 2 foundation: the asset master
--
--  Created by the AddAssetMaster migration. The reasoning for every
--  table, key and constraint below is in docs/asset-master-design.md.
--
--  Two conventions hold throughout:
--    * Nothing cascades into history. Assets, categories and locations
--      are retired or deactivated, never deleted, so those foreign keys
--      are ON DELETE RESTRICT.
--    * No column defaults. The application always supplies the value;
--      a default that differs from the CLR default is how an inactive
--      row gets silently saved as active.
-- =====================================================================

BEGIN;

-- ---------------------------------------------------------------------
-- asset_categories
-- The classification tree: HVAC -> Chiller -> Centrifugal. Estate-wide,
-- not per site. parent_category_id is the truth; path is derived from
-- it so "everything under HVAC" is a prefix match on a unique index
-- (path LIKE 'HVAC/%') rather than a recursive query.
-- ---------------------------------------------------------------------
CREATE TABLE asset_categories (
    id                      uuid            PRIMARY KEY,
    parent_category_id      uuid            NULL,
    code                    varchar(32)     NOT NULL,
    name                    varchar(150)    NOT NULL,
    description             varchar(400)    NULL,
    path                    varchar(400)    NOT NULL,
    depth                   integer         NOT NULL,
    default_criticality     smallint        NULL,
    expected_life_months    integer         NULL,
    is_active               boolean         NOT NULL,
    created_at_utc          timestamptz     NOT NULL,
    updated_at_utc          timestamptz     NULL,
    CONSTRAINT fk_asset_categories_parent
        FOREIGN KEY (parent_category_id) REFERENCES asset_categories (id) ON DELETE RESTRICT,
    CONSTRAINT ck_asset_categories_depth_non_negative
        CHECK (depth >= 0),
    CONSTRAINT ck_asset_categories_not_own_parent
        CHECK (parent_category_id IS NULL OR parent_category_id <> id),
    CONSTRAINT ck_asset_categories_default_criticality_range
        CHECK (default_criticality IS NULL OR default_criticality BETWEEN 0 AND 3),
    CONSTRAINT ck_asset_categories_expected_life_positive
        CHECK (expected_life_months IS NULL OR expected_life_months > 0)
);

CREATE UNIQUE INDEX ix_asset_categories_code ON asset_categories (code);
CREATE UNIQUE INDEX ix_asset_categories_path ON asset_categories (path);
CREATE INDEX ix_asset_categories_parent_category_id ON asset_categories (parent_category_id);

-- ---------------------------------------------------------------------
-- locations
-- The tree of places beneath a site: building, floor, zone, room.
-- type: 0 Building, 1 Floor, 2 Zone, 3 Room, 4 External.
--
-- Every row carries site_id directly, so site scoping is one indexed
-- column. (id, site_id) is redundant as a key and exists only as the
-- target of composite foreign keys: referencing both columns is what
-- lets the database guarantee that a child location, or an asset, is
-- in the same site as the location it points at.
-- ---------------------------------------------------------------------
CREATE TABLE locations (
    id                  uuid            PRIMARY KEY,
    site_id             uuid            NOT NULL,
    parent_location_id  uuid            NULL,
    type                smallint        NOT NULL,
    code                varchar(64)     NOT NULL,
    name                varchar(200)    NOT NULL,
    path                varchar(600)    NOT NULL,
    depth               integer         NOT NULL,
    gross_area_sqft     numeric(18,2)   NULL,
    is_active           boolean         NOT NULL,
    created_at_utc      timestamptz     NOT NULL,
    updated_at_utc      timestamptz     NULL,
    CONSTRAINT ak_locations_id_site_id UNIQUE (id, site_id),
    CONSTRAINT fk_locations_site
        FOREIGN KEY (site_id) REFERENCES sites (id) ON DELETE RESTRICT,
    CONSTRAINT fk_locations_parent_same_site
        FOREIGN KEY (parent_location_id, site_id) REFERENCES locations (id, site_id) ON DELETE RESTRICT,
    CONSTRAINT ck_locations_type_range
        CHECK (type BETWEEN 0 AND 4),
    CONSTRAINT ck_locations_depth_non_negative
        CHECK (depth >= 0),
    CONSTRAINT ck_locations_not_own_parent
        CHECK (parent_location_id IS NULL OR parent_location_id <> id),
    CONSTRAINT ck_locations_gross_area_non_negative
        CHECK (gross_area_sqft IS NULL OR gross_area_sqft >= 0)
);

CREATE UNIQUE INDEX ix_locations_site_id_code ON locations (site_id, code);
CREATE UNIQUE INDEX ix_locations_site_id_path ON locations (site_id, path);
CREATE INDEX ix_locations_parent_location_id ON locations (parent_location_id, site_id);

-- ---------------------------------------------------------------------
-- assets
-- The master record. Never deleted: retirement and disposal are
-- statuses, because work-order history, compliance evidence and
-- depreciation go on referring to the asset afterwards.
--
-- status:      0 Planned, 1 InService, 2 UnderMaintenance,
--              3 OutOfService, 4 Retired, 5 Disposed
-- criticality: 0 Low, 1 Medium, 2 High, 3 Critical
--
-- Optimistic concurrency uses the xmin system column, so there is no
-- row-version column to declare here.
-- ---------------------------------------------------------------------
CREATE TABLE assets (
    id                      uuid            PRIMARY KEY,
    asset_tag               varchar(64)     NOT NULL,
    name                    varchar(200)    NOT NULL,
    description             varchar(2000)   NULL,
    category_id             uuid            NOT NULL,
    site_id                 uuid            NOT NULL,
    location_id             uuid            NULL,
    parent_asset_id         uuid            NULL,
    status                  smallint        NOT NULL,
    criticality             smallint        NOT NULL,
    manufacturer            varchar(150)    NULL,
    model                   varchar(150)    NULL,
    serial_number           varchar(150)    NULL,
    barcode                 varchar(128)    NULL,
    purchase_date           date            NULL,
    purchase_cost           numeric(18,2)   NULL,
    currency_code           char(3)         NULL,
    commissioned_on         date            NULL,
    warranty_expires_on     date            NULL,
    expected_life_months    integer         NULL,
    retired_at_utc          timestamptz     NULL,
    retirement_reason       varchar(400)    NULL,
    disposed_at_utc         timestamptz     NULL,
    notes                   varchar(4000)   NULL,
    created_at_utc          timestamptz     NOT NULL,
    updated_at_utc          timestamptz     NULL,
    CONSTRAINT fk_assets_category
        FOREIGN KEY (category_id) REFERENCES asset_categories (id) ON DELETE RESTRICT,
    CONSTRAINT fk_assets_site
        FOREIGN KEY (site_id) REFERENCES sites (id) ON DELETE RESTRICT,
    -- Composite: an asset cannot be placed in a room that belongs to a
    -- different site from the one it is registered at.
    CONSTRAINT fk_assets_location_same_site
        FOREIGN KEY (location_id, site_id) REFERENCES locations (id, site_id) ON DELETE RESTRICT,
    CONSTRAINT fk_assets_parent
        FOREIGN KEY (parent_asset_id) REFERENCES assets (id) ON DELETE RESTRICT,
    CONSTRAINT ck_assets_status_range
        CHECK (status BETWEEN 0 AND 5),
    CONSTRAINT ck_assets_criticality_range
        CHECK (criticality BETWEEN 0 AND 3),
    CONSTRAINT ck_assets_not_own_parent
        CHECK (parent_asset_id IS NULL OR parent_asset_id <> id),
    CONSTRAINT ck_assets_purchase_cost_non_negative
        CHECK (purchase_cost IS NULL OR purchase_cost >= 0),
    -- A cost with no currency is a number nobody can add up.
    CONSTRAINT ck_assets_cost_has_currency
        CHECK (purchase_cost IS NULL OR currency_code IS NOT NULL),
    CONSTRAINT ck_assets_expected_life_positive
        CHECK (expected_life_months IS NULL OR expected_life_months > 0),
    -- Status and its timestamps cannot disagree.
    CONSTRAINT ck_assets_retired_has_date
        CHECK (status NOT IN (4, 5) OR retired_at_utc IS NOT NULL),
    CONSTRAINT ck_assets_disposed_has_date
        CHECK ((status = 5) = (disposed_at_utc IS NOT NULL))
);

CREATE UNIQUE INDEX ix_assets_asset_tag ON assets (asset_tag);
CREATE UNIQUE INDEX ix_assets_barcode ON assets (barcode) WHERE barcode IS NOT NULL;
CREATE INDEX ix_assets_site_id_status ON assets (site_id, status);
CREATE INDEX ix_assets_category_id ON assets (category_id);
CREATE INDEX ix_assets_location_id ON assets (location_id, site_id);
CREATE INDEX ix_assets_parent_asset_id ON assets (parent_asset_id);
-- Not unique: two manufacturers can issue the same serial.
CREATE INDEX ix_assets_serial_number ON assets (serial_number);

-- ---------------------------------------------------------------------
-- asset_lifecycle_events
-- Append-only history: nothing updates or deletes a row. The from/to
-- columns are populated only for the event types they apply to.
-- actor_email is denormalised so the history stays readable once the
-- account is deleted and performed_by_user_id goes null.
--
-- event_type: 0 Registered, 1 Commissioned, 2 Relocated, 3 Transferred,
--             4 StatusChanged, 5 Serviced, 6 Retired, 7 Disposed,
--             8 Updated
-- ---------------------------------------------------------------------
CREATE TABLE asset_lifecycle_events (
    id                      bigint          GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    asset_id                uuid            NOT NULL,
    event_type              smallint        NOT NULL,
    occurred_at_utc         timestamptz     NOT NULL,
    performed_by_user_id    uuid            NULL,
    actor_email             varchar(256)    NULL,
    from_site_id            uuid            NULL,
    to_site_id              uuid            NULL,
    from_location_id        uuid            NULL,
    to_location_id          uuid            NULL,
    from_status             smallint        NULL,
    to_status               smallint        NULL,
    notes                   varchar(2000)   NULL,
    details                 jsonb           NULL,
    CONSTRAINT fk_asset_lifecycle_events_asset
        FOREIGN KEY (asset_id) REFERENCES assets (id) ON DELETE RESTRICT,
    CONSTRAINT fk_asset_lifecycle_events_performed_by
        FOREIGN KEY (performed_by_user_id) REFERENCES users (id) ON DELETE SET NULL,
    CONSTRAINT fk_asset_lifecycle_events_from_site
        FOREIGN KEY (from_site_id) REFERENCES sites (id) ON DELETE RESTRICT,
    CONSTRAINT fk_asset_lifecycle_events_to_site
        FOREIGN KEY (to_site_id) REFERENCES sites (id) ON DELETE RESTRICT,
    CONSTRAINT fk_asset_lifecycle_events_from_location
        FOREIGN KEY (from_location_id) REFERENCES locations (id) ON DELETE RESTRICT,
    CONSTRAINT fk_asset_lifecycle_events_to_location
        FOREIGN KEY (to_location_id) REFERENCES locations (id) ON DELETE RESTRICT,
    CONSTRAINT ck_asset_lifecycle_events_event_type_range
        CHECK (event_type BETWEEN 0 AND 8),
    CONSTRAINT ck_asset_lifecycle_events_from_status_range
        CHECK (from_status IS NULL OR from_status BETWEEN 0 AND 5),
    CONSTRAINT ck_asset_lifecycle_events_to_status_range
        CHECK (to_status IS NULL OR to_status BETWEEN 0 AND 5)
);

-- An asset's timeline, newest first, is the only way this table is read.
CREATE INDEX ix_asset_lifecycle_events_asset_id_occurred_at_utc
    ON asset_lifecycle_events (asset_id, occurred_at_utc DESC);
CREATE INDEX ix_asset_lifecycle_events_performed_by_user_id ON asset_lifecycle_events (performed_by_user_id);
CREATE INDEX ix_asset_lifecycle_events_from_site_id ON asset_lifecycle_events (from_site_id);
CREATE INDEX ix_asset_lifecycle_events_to_site_id ON asset_lifecycle_events (to_site_id);
CREATE INDEX ix_asset_lifecycle_events_from_location_id ON asset_lifecycle_events (from_location_id);
CREATE INDEX ix_asset_lifecycle_events_to_location_id ON asset_lifecycle_events (to_location_id);

-- ---------------------------------------------------------------------
-- asset_documents
-- Metadata for a file attached to an asset. The bytes live in object
-- storage under storage_key; a database is the wrong place for a PDF.
--
-- document_type: 0 Manual, 1 Warranty, 2 Certificate, 3 Drawing,
--                4 Photograph, 5 Other
-- ---------------------------------------------------------------------
CREATE TABLE asset_documents (
    id                      uuid            PRIMARY KEY,
    asset_id                uuid            NOT NULL,
    document_type           smallint        NOT NULL,
    title                   varchar(200)    NOT NULL,
    file_name               varchar(260)    NOT NULL,
    content_type            varchar(127)    NOT NULL,
    size_bytes              bigint          NOT NULL,
    storage_key             varchar(512)    NOT NULL,
    valid_until             date            NULL,
    uploaded_by_user_id     uuid            NULL,
    uploaded_at_utc         timestamptz     NOT NULL,
    CONSTRAINT fk_asset_documents_asset
        FOREIGN KEY (asset_id) REFERENCES assets (id) ON DELETE RESTRICT,
    CONSTRAINT fk_asset_documents_uploaded_by
        FOREIGN KEY (uploaded_by_user_id) REFERENCES users (id) ON DELETE SET NULL,
    CONSTRAINT ck_asset_documents_document_type_range
        CHECK (document_type BETWEEN 0 AND 5),
    CONSTRAINT ck_asset_documents_size_non_negative
        CHECK (size_bytes >= 0)
);

CREATE INDEX ix_asset_documents_asset_id ON asset_documents (asset_id);
CREATE UNIQUE INDEX ix_asset_documents_storage_key ON asset_documents (storage_key);
CREATE INDEX ix_asset_documents_uploaded_by_user_id ON asset_documents (uploaded_by_user_id);
-- "Which certificates lapse in the next 30 days?" Only rows that can lapse.
CREATE INDEX ix_asset_documents_valid_until ON asset_documents (valid_until) WHERE valid_until IS NOT NULL;

-- ---------------------------------------------------------------------
-- asset_meters
-- Something measurable on an asset. Separate from the readings so the
-- unit and type are stated once.
--
-- meter_type: 0 Cumulative (only goes up; usage is the difference
--             between readings), 1 Gauge (a point-in-time value)
-- ---------------------------------------------------------------------
CREATE TABLE asset_meters (
    id              uuid            PRIMARY KEY,
    asset_id        uuid            NOT NULL,
    code            varchar(32)     NOT NULL,
    name            varchar(150)    NOT NULL,
    unit            varchar(32)     NOT NULL,
    meter_type      smallint        NOT NULL,
    is_active       boolean         NOT NULL,
    created_at_utc  timestamptz     NOT NULL,
    updated_at_utc  timestamptz     NULL,
    CONSTRAINT fk_asset_meters_asset
        FOREIGN KEY (asset_id) REFERENCES assets (id) ON DELETE RESTRICT,
    CONSTRAINT ck_asset_meters_meter_type_range
        CHECK (meter_type BETWEEN 0 AND 1)
);

CREATE UNIQUE INDEX ix_asset_meters_asset_id_code ON asset_meters (asset_id, code);

-- ---------------------------------------------------------------------
-- meter_readings
-- One value from a meter at a moment in time. The one cascade in the
-- asset master: a reading means nothing without its meter.
--
-- source: 0 Manual, 1 Imported, 2 Sensor
-- ---------------------------------------------------------------------
CREATE TABLE meter_readings (
    id                      bigint          GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    meter_id                uuid            NOT NULL,
    reading_value           numeric(18,4)   NOT NULL,
    read_at_utc             timestamptz     NOT NULL,
    source                  smallint        NOT NULL,
    recorded_by_user_id     uuid            NULL,
    notes                   varchar(400)    NULL,
    created_at_utc          timestamptz     NOT NULL,
    CONSTRAINT fk_meter_readings_meter
        FOREIGN KEY (meter_id) REFERENCES asset_meters (id) ON DELETE CASCADE,
    CONSTRAINT fk_meter_readings_recorded_by
        FOREIGN KEY (recorded_by_user_id) REFERENCES users (id) ON DELETE SET NULL,
    CONSTRAINT ck_meter_readings_source_range
        CHECK (source BETWEEN 0 AND 2),
    CONSTRAINT ck_meter_readings_value_non_negative
        CHECK (reading_value >= 0)
);

-- Unique: a meter cannot have had two values at one instant, and an
-- import delivered twice must not double-count.
CREATE UNIQUE INDEX ix_meter_readings_meter_id_read_at_utc ON meter_readings (meter_id, read_at_utc DESC);
CREATE INDEX ix_meter_readings_recorded_by_user_id ON meter_readings (recorded_by_user_id);

-- =====================================================================
--  Sprint 3 — Maintenance
--
--  Work orders and the plans that raise preventive work. The status
--  column is moved only by the state machine in WorkOrder.Transitions;
--  the CHECKs here keep a status and its timestamps from disagreeing
--  for everything that is not that code.
-- =====================================================================

-- ---------------------------------------------------------------------
-- maintenance_plans
-- A PPM schedule against one asset, or every in-service asset of a
-- category at a site. next_due_on is site-local.
-- ---------------------------------------------------------------------
CREATE TABLE maintenance_plans (
    id                      uuid            PRIMARY KEY,
    name                    varchar(200)    NOT NULL,
    instructions            varchar(4000)   NULL,
    site_id                 uuid            NOT NULL,
    asset_id                uuid            NULL,
    category_id             uuid            NULL,
    interval_unit           smallint        NOT NULL,
    interval_value          integer         NOT NULL,
    next_due_on             date            NOT NULL,
    lead_days               integer         NOT NULL,
    priority                smallint        NOT NULL,
    estimated_minutes       integer         NULL,
    is_active               boolean         NOT NULL,
    last_generated_at_utc   timestamptz     NULL,
    created_at_utc          timestamptz     NOT NULL,
    updated_at_utc          timestamptz     NULL,
    CONSTRAINT fk_maintenance_plans_site     FOREIGN KEY (site_id)     REFERENCES sites (id)            ON DELETE RESTRICT,
    CONSTRAINT fk_maintenance_plans_asset    FOREIGN KEY (asset_id)    REFERENCES assets (id)           ON DELETE RESTRICT,
    CONSTRAINT fk_maintenance_plans_category FOREIGN KEY (category_id) REFERENCES asset_categories (id) ON DELETE RESTRICT,
    CONSTRAINT ck_maintenance_plans_one_target           CHECK ((asset_id IS NULL) <> (category_id IS NULL)),
    CONSTRAINT ck_maintenance_plans_interval_unit_range  CHECK (interval_unit BETWEEN 0 AND 3),
    CONSTRAINT ck_maintenance_plans_interval_positive    CHECK (interval_value > 0),
    CONSTRAINT ck_maintenance_plans_lead_days_non_negative CHECK (lead_days >= 0),
    CONSTRAINT ck_maintenance_plans_priority_range       CHECK (priority BETWEEN 0 AND 3)
);

-- The scheduler's query: active plans by due date.
CREATE INDEX ix_maintenance_plans_is_active_next_due_on ON maintenance_plans (is_active, next_due_on);
CREATE INDEX ix_maintenance_plans_site_id     ON maintenance_plans (site_id);
CREATE INDEX ix_maintenance_plans_asset_id    ON maintenance_plans (asset_id);
CREATE INDEX ix_maintenance_plans_category_id ON maintenance_plans (category_id);

CREATE TABLE maintenance_tasks (
    id                      uuid            PRIMARY KEY,
    maintenance_plan_id     uuid            NOT NULL,
    sequence                integer         NOT NULL,
    description             varchar(500)    NOT NULL,
    CONSTRAINT fk_maintenance_tasks_plan FOREIGN KEY (maintenance_plan_id) REFERENCES maintenance_plans (id) ON DELETE CASCADE
);

CREATE INDEX ix_maintenance_tasks_plan_id_sequence ON maintenance_tasks (maintenance_plan_id, sequence);

-- ---------------------------------------------------------------------
-- work_orders
-- number is an identity column, shown as WO-000123. assigned_vendor_id
-- gains its foreign key in Sprint 4, service_request_id in Sprint 5.
-- ---------------------------------------------------------------------
CREATE TABLE work_orders (
    id                      uuid            PRIMARY KEY,
    number                  bigint          GENERATED ALWAYS AS IDENTITY,
    type                    smallint        NOT NULL,
    priority                smallint        NOT NULL,
    status                  smallint        NOT NULL,
    title                   varchar(200)    NOT NULL,
    description             varchar(4000)   NULL,
    site_id                 uuid            NOT NULL,
    asset_id                uuid            NULL,
    location_id             uuid            NULL,
    requested_by_user_id    uuid            NULL,
    assigned_to_user_id     uuid            NULL,
    assigned_vendor_id      uuid            NULL,
    due_at_utc              timestamptz     NULL,
    estimated_cost          numeric(18,2)   NULL,
    currency_code           char(3)         NULL,
    maintenance_plan_id     uuid            NULL,
    planned_for             date            NULL,
    service_request_id      uuid            NULL,
    approved_at_utc         timestamptz     NULL,
    approved_by_user_id     uuid            NULL,
    assigned_at_utc         timestamptz     NULL,
    started_at_utc          timestamptz     NULL,
    completed_at_utc        timestamptz     NULL,
    completed_by_user_id    uuid            NULL,
    completion_notes        varchar(4000)   NULL,
    verified_at_utc         timestamptz     NULL,
    verified_by_user_id     uuid            NULL,
    closed_at_utc           timestamptz     NULL,
    cancelled_at_utc        timestamptz     NULL,
    cancellation_reason     varchar(400)    NULL,
    created_at_utc          timestamptz     NOT NULL,
    updated_at_utc          timestamptz     NULL,
    CONSTRAINT fk_work_orders_site             FOREIGN KEY (site_id)              REFERENCES sites (id)              ON DELETE RESTRICT,
    CONSTRAINT fk_work_orders_asset            FOREIGN KEY (asset_id)             REFERENCES assets (id)             ON DELETE RESTRICT,
    CONSTRAINT fk_work_orders_location_same_site FOREIGN KEY (location_id, site_id) REFERENCES locations (id, site_id) ON DELETE RESTRICT,
    CONSTRAINT fk_work_orders_maintenance_plan FOREIGN KEY (maintenance_plan_id)  REFERENCES maintenance_plans (id)  ON DELETE RESTRICT,
    CONSTRAINT fk_work_orders_requested_by     FOREIGN KEY (requested_by_user_id) REFERENCES users (id) ON DELETE SET NULL,
    CONSTRAINT fk_work_orders_assigned_to      FOREIGN KEY (assigned_to_user_id)  REFERENCES users (id) ON DELETE SET NULL,
    CONSTRAINT fk_work_orders_approved_by      FOREIGN KEY (approved_by_user_id)  REFERENCES users (id) ON DELETE SET NULL,
    CONSTRAINT fk_work_orders_completed_by     FOREIGN KEY (completed_by_user_id) REFERENCES users (id) ON DELETE SET NULL,
    CONSTRAINT fk_work_orders_verified_by      FOREIGN KEY (verified_by_user_id)  REFERENCES users (id) ON DELETE SET NULL,
    CONSTRAINT ck_work_orders_type_range     CHECK (type BETWEEN 0 AND 3),
    CONSTRAINT ck_work_orders_priority_range CHECK (priority BETWEEN 0 AND 3),
    CONSTRAINT ck_work_orders_status_range   CHECK (status BETWEEN 0 AND 8),
    CONSTRAINT ck_work_orders_estimated_cost_non_negative CHECK (estimated_cost IS NULL OR estimated_cost >= 0),
    CONSTRAINT ck_work_orders_cost_has_currency CHECK (estimated_cost IS NULL OR currency_code IS NOT NULL),
    CONSTRAINT ck_work_orders_plan_has_date     CHECK ((maintenance_plan_id IS NULL) = (planned_for IS NULL)),
    CONSTRAINT ck_work_orders_cancelled_has_date CHECK (status <> 8 OR cancelled_at_utc IS NOT NULL),
    CONSTRAINT ck_work_orders_completed_has_date CHECK (status NOT IN (5, 6, 7) OR completed_at_utc IS NOT NULL)
);

CREATE UNIQUE INDEX ix_work_orders_number ON work_orders (number);
-- The work queue's default view: one site, by status.
CREATE INDEX ix_work_orders_site_id_status     ON work_orders (site_id, status);
CREATE INDEX ix_work_orders_assigned_to_status ON work_orders (assigned_to_user_id, status);
CREATE INDEX ix_work_orders_asset_id           ON work_orders (asset_id);
CREATE INDEX ix_work_orders_location_id        ON work_orders (location_id, site_id);
CREATE INDEX ix_work_orders_assigned_vendor_id ON work_orders (assigned_vendor_id);
CREATE INDEX ix_work_orders_service_request_id ON work_orders (service_request_id);
CREATE INDEX ix_work_orders_requested_by_user_id ON work_orders (requested_by_user_id);
CREATE INDEX ix_work_orders_approved_by_user_id  ON work_orders (approved_by_user_id);
CREATE INDEX ix_work_orders_completed_by_user_id ON work_orders (completed_by_user_id);
CREATE INDEX ix_work_orders_verified_by_user_id  ON work_orders (verified_by_user_id);
-- What makes PPM generation idempotent: one job per plan, asset and due
-- date, however many times — or in however many instances — it runs.
CREATE UNIQUE INDEX ix_work_orders_plan_asset_planned_for
    ON work_orders (maintenance_plan_id, asset_id, planned_for)
    WHERE maintenance_plan_id IS NOT NULL;

CREATE TABLE work_order_tasks (
    id                      uuid            PRIMARY KEY,
    work_order_id           uuid            NOT NULL,
    sequence                integer         NOT NULL,
    description             varchar(500)    NOT NULL,
    is_done                 boolean         NOT NULL,
    done_at_utc             timestamptz     NULL,
    done_by_user_id         uuid            NULL,
    CONSTRAINT fk_work_order_tasks_work_order FOREIGN KEY (work_order_id)   REFERENCES work_orders (id) ON DELETE CASCADE,
    CONSTRAINT fk_work_order_tasks_done_by    FOREIGN KEY (done_by_user_id) REFERENCES users (id)       ON DELETE SET NULL
);

CREATE INDEX ix_work_order_tasks_work_order_id_sequence ON work_order_tasks (work_order_id, sequence);
CREATE INDEX ix_work_order_tasks_done_by_user_id ON work_order_tasks (done_by_user_id);

-- Append-only. Status changes are written here by the service as they
-- happen, so this is also the work order's history.
CREATE TABLE work_order_logs (
    id                      bigint          GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    work_order_id           uuid            NOT NULL,
    type                    smallint        NOT NULL,
    created_at_utc          timestamptz     NOT NULL,
    created_by_user_id      uuid            NULL,
    actor_email             varchar(256)    NULL,
    notes                   varchar(4000)   NULL,
    labour_minutes          integer         NULL,
    part_description        varchar(200)    NULL,
    quantity                numeric(18,3)   NULL,
    unit_cost               numeric(18,2)   NULL,
    cost                    numeric(18,2)   NULL,
    from_status             smallint        NULL,
    to_status               smallint        NULL,
    CONSTRAINT fk_work_order_logs_work_order FOREIGN KEY (work_order_id)      REFERENCES work_orders (id) ON DELETE CASCADE,
    CONSTRAINT fk_work_order_logs_created_by FOREIGN KEY (created_by_user_id) REFERENCES users (id)       ON DELETE SET NULL,
    CONSTRAINT ck_work_order_logs_type_range        CHECK (type BETWEEN 0 AND 4),
    CONSTRAINT ck_work_order_logs_labour_positive   CHECK (labour_minutes IS NULL OR labour_minutes > 0),
    CONSTRAINT ck_work_order_logs_cost_non_negative CHECK (cost IS NULL OR cost >= 0)
);

CREATE INDEX ix_work_order_logs_work_order_id_created_at_utc ON work_order_logs (work_order_id, created_at_utc);
CREATE INDEX ix_work_order_logs_created_by_user_id ON work_order_logs (created_by_user_id);

CREATE TABLE work_order_approvals (
    id                      uuid            PRIMARY KEY,
    work_order_id           uuid            NOT NULL,
    decision                smallint        NOT NULL,
    amount                  numeric(18,2)   NULL,
    notes                   varchar(2000)   NULL,
    decided_by_user_id      uuid            NULL,
    actor_email             varchar(256)    NULL,
    decided_at_utc          timestamptz     NOT NULL,
    CONSTRAINT fk_work_order_approvals_work_order FOREIGN KEY (work_order_id)      REFERENCES work_orders (id) ON DELETE CASCADE,
    CONSTRAINT fk_work_order_approvals_decided_by FOREIGN KEY (decided_by_user_id) REFERENCES users (id)       ON DELETE SET NULL,
    CONSTRAINT ck_work_order_approvals_decision_range CHECK (decision BETWEEN 0 AND 1)
);

CREATE INDEX ix_work_order_approvals_work_order_id      ON work_order_approvals (work_order_id);
CREATE INDEX ix_work_order_approvals_decided_by_user_id ON work_order_approvals (decided_by_user_id);

-- =====================================================================
--  Sprint 4 — Vendors
--
--  Contractors, their people, contracts with SLAs, and evaluations.
--  vendor_contacts.user_id is what scopes a Vendor User account to one
--  company's work, so it is unique.
-- =====================================================================

CREATE TABLE vendors (
    id                      uuid            PRIMARY KEY,
    code                    varchar(32)     NOT NULL,
    name                    varchar(200)    NOT NULL,
    trade                   varchar(100)    NULL,
    status                  smallint        NOT NULL,
    email                   varchar(256)    NULL,
    phone                   varchar(32)     NULL,
    website                 varchar(256)    NULL,
    address_line1           varchar(200)    NULL,
    city                    varchar(100)    NULL,
    country                 varchar(100)    NULL,
    tax_number              varchar(64)     NULL,
    insurance_provider      varchar(200)    NULL,
    insurance_policy_number varchar(100)    NULL,
    -- No date means no cover on record, which blocks assignment.
    insurance_expires_on    date            NULL,
    notes                   varchar(4000)   NULL,
    created_at_utc          timestamptz     NOT NULL,
    updated_at_utc          timestamptz     NULL,
    CONSTRAINT ck_vendors_status_range CHECK (status BETWEEN 0 AND 3)
);

CREATE UNIQUE INDEX ix_vendors_code   ON vendors (code);
CREATE INDEX ix_vendors_status        ON vendors (status);
CREATE INDEX ix_vendors_insurance_expires_on ON vendors (insurance_expires_on) WHERE insurance_expires_on IS NOT NULL;

CREATE TABLE vendor_contacts (
    id                      uuid            PRIMARY KEY,
    vendor_id               uuid            NOT NULL,
    name                    varchar(200)    NOT NULL,
    email                   varchar(256)    NULL,
    phone                   varchar(32)     NULL,
    job_title               varchar(150)    NULL,
    is_primary              boolean         NOT NULL,
    user_id                 uuid            NULL,
    created_at_utc          timestamptz     NOT NULL,
    updated_at_utc          timestamptz     NULL,
    CONSTRAINT fk_vendor_contacts_vendor FOREIGN KEY (vendor_id) REFERENCES vendors (id) ON DELETE CASCADE,
    CONSTRAINT fk_vendor_contacts_user   FOREIGN KEY (user_id)   REFERENCES users (id)   ON DELETE SET NULL
);

CREATE INDEX ix_vendor_contacts_vendor_id ON vendor_contacts (vendor_id);
-- One account, one vendor.
CREATE UNIQUE INDEX ix_vendor_contacts_user_id ON vendor_contacts (user_id) WHERE user_id IS NOT NULL;

CREATE TABLE contracts (
    id                      uuid            PRIMARY KEY,
    vendor_id               uuid            NOT NULL,
    reference               varchar(64)     NOT NULL,
    title                   varchar(200)    NOT NULL,
    scope                   varchar(4000)   NULL,
    site_id                 uuid            NULL,        -- NULL: estate-wide
    starts_on               date            NOT NULL,
    ends_on                 date            NOT NULL,
    renewal_notice_days     integer         NOT NULL,
    value                   numeric(18,2)   NULL,
    currency_code           char(3)         NULL,
    terminated_at_utc       timestamptz     NULL,
    termination_reason      varchar(400)    NULL,
    created_at_utc          timestamptz     NOT NULL,
    updated_at_utc          timestamptz     NULL,
    CONSTRAINT fk_contracts_vendor FOREIGN KEY (vendor_id) REFERENCES vendors (id) ON DELETE RESTRICT,
    CONSTRAINT fk_contracts_site   FOREIGN KEY (site_id)   REFERENCES sites (id)   ON DELETE RESTRICT,
    CONSTRAINT ck_contracts_dates_ordered           CHECK (ends_on >= starts_on),
    CONSTRAINT ck_contracts_value_non_negative      CHECK (value IS NULL OR value >= 0),
    CONSTRAINT ck_contracts_value_has_currency      CHECK (value IS NULL OR currency_code IS NOT NULL),
    CONSTRAINT ck_contracts_renewal_notice_non_negative CHECK (renewal_notice_days >= 0)
);

CREATE UNIQUE INDEX ix_contracts_reference     ON contracts (reference);
CREATE INDEX ix_contracts_vendor_id_ends_on    ON contracts (vendor_id, ends_on);
CREATE INDEX ix_contracts_site_id              ON contracts (site_id);

CREATE TABLE service_level_agreements (
    id                      uuid            PRIMARY KEY,
    contract_id             uuid            NOT NULL,
    priority                smallint        NOT NULL,
    response_minutes        integer         NOT NULL,
    resolution_minutes      integer         NOT NULL,
    CONSTRAINT fk_service_level_agreements_contract FOREIGN KEY (contract_id) REFERENCES contracts (id) ON DELETE CASCADE,
    CONSTRAINT ck_service_level_agreements_priority_range CHECK (priority BETWEEN 0 AND 3),
    CONSTRAINT ck_service_level_agreements_response_positive CHECK (response_minutes > 0),
    CONSTRAINT ck_service_level_agreements_resolution_after_response CHECK (resolution_minutes >= response_minutes)
);

CREATE UNIQUE INDEX ix_service_level_agreements_contract_id_priority ON service_level_agreements (contract_id, priority);

-- The four scores are judgement; the work-order figures are computed from
-- Maintenance when the evaluation is recorded and stored beside them.
CREATE TABLE vendor_evaluations (
    id                      uuid            PRIMARY KEY,
    vendor_id               uuid            NOT NULL,
    period_start            date            NOT NULL,
    period_end              date            NOT NULL,
    quality_score           integer         NOT NULL,
    timeliness_score        integer         NOT NULL,
    cost_score              integer         NOT NULL,
    safety_score            integer         NOT NULL,
    comments                varchar(4000)   NULL,
    work_orders_completed   integer         NOT NULL,
    work_orders_on_time     integer         NOT NULL,
    evaluated_by_user_id    uuid            NULL,
    actor_email             varchar(256)    NULL,
    evaluated_at_utc        timestamptz     NOT NULL,
    CONSTRAINT fk_vendor_evaluations_vendor       FOREIGN KEY (vendor_id)            REFERENCES vendors (id) ON DELETE RESTRICT,
    CONSTRAINT fk_vendor_evaluations_evaluated_by FOREIGN KEY (evaluated_by_user_id) REFERENCES users (id)   ON DELETE SET NULL,
    CONSTRAINT ck_vendor_evaluations_period_ordered CHECK (period_end >= period_start),
    CONSTRAINT ck_vendor_evaluations_quality_score_range    CHECK (quality_score BETWEEN 1 AND 5),
    CONSTRAINT ck_vendor_evaluations_timeliness_score_range CHECK (timeliness_score BETWEEN 1 AND 5),
    CONSTRAINT ck_vendor_evaluations_cost_score_range       CHECK (cost_score BETWEEN 1 AND 5),
    CONSTRAINT ck_vendor_evaluations_safety_score_range     CHECK (safety_score BETWEEN 1 AND 5),
    CONSTRAINT ck_vendor_evaluations_on_time_within_completed CHECK (work_orders_on_time <= work_orders_completed)
);

CREATE INDEX ix_vendor_evaluations_vendor_id_period_end ON vendor_evaluations (vendor_id, period_end);
CREATE INDEX ix_vendor_evaluations_evaluated_by_user_id ON vendor_evaluations (evaluated_by_user_id);

ALTER TABLE work_orders
    ADD CONSTRAINT fk_work_orders_assigned_vendor
    FOREIGN KEY (assigned_vendor_id) REFERENCES vendors (id) ON DELETE RESTRICT;

-- =====================================================================
--  Sprint 5 — Helpdesk
--
--  Tickets, their categories and SLA policies, and the comment thread.
--  The SLA clock pauses while a ticket waits on the requester or on
--  parts: resolution_due_at_utc moves out by every banked minute of
--  pause, and is stored so "which tickets are late" is an index scan.
-- =====================================================================

CREATE TABLE request_categories (
    id                      uuid            PRIMARY KEY,
    code                    varchar(32)     NOT NULL,
    name                    varchar(150)    NOT NULL,
    description             varchar(400)    NULL,
    default_priority        smallint        NOT NULL,
    is_active               boolean         NOT NULL,
    created_at_utc          timestamptz     NOT NULL,
    updated_at_utc          timestamptz     NULL,
    CONSTRAINT ck_request_categories_default_priority_range CHECK (default_priority BETWEEN 0 AND 3)
);

CREATE UNIQUE INDEX ix_request_categories_code ON request_categories (code);

-- A category's own policy for a priority, or — category_id NULL — the
-- estate-wide default for it. One of each, enforced by two partial indexes
-- because NULLs are distinct.
CREATE TABLE sla_policies (
    id                      uuid            PRIMARY KEY,
    category_id             uuid            NULL,
    priority                smallint        NOT NULL,
    response_minutes        integer         NOT NULL,
    resolution_minutes      integer         NOT NULL,
    created_at_utc          timestamptz     NOT NULL,
    updated_at_utc          timestamptz     NULL,
    CONSTRAINT fk_sla_policies_category FOREIGN KEY (category_id) REFERENCES request_categories (id) ON DELETE CASCADE,
    CONSTRAINT ck_sla_policies_priority_range CHECK (priority BETWEEN 0 AND 3),
    CONSTRAINT ck_sla_policies_response_positive CHECK (response_minutes > 0),
    CONSTRAINT ck_sla_policies_resolution_after_response CHECK (resolution_minutes >= response_minutes)
);

CREATE UNIQUE INDEX ix_sla_policies_category_id_priority ON sla_policies (category_id, priority) WHERE category_id IS NOT NULL;
CREATE UNIQUE INDEX ix_sla_policies_default_priority     ON sla_policies (priority)              WHERE category_id IS NULL;

CREATE TABLE service_requests (
    id                          uuid            PRIMARY KEY,
    number                      bigint          GENERATED ALWAYS AS IDENTITY,
    title                       varchar(200)    NOT NULL,
    description                 varchar(4000)   NULL,
    site_id                     uuid            NOT NULL,
    location_id                 uuid            NULL,
    asset_id                    uuid            NULL,
    category_id                 uuid            NOT NULL,
    priority                    smallint        NOT NULL,
    status                      smallint        NOT NULL,
    requester_user_id           uuid            NULL,
    requester_email             varchar(256)    NULL,
    assigned_to_user_id         uuid            NULL,
    -- Copied from the policy when raised: a later policy change does not move goalposts.
    response_target_minutes     integer         NULL,
    resolution_target_minutes   integer         NULL,
    response_due_at_utc         timestamptz     NULL,
    resolution_due_at_utc       timestamptz     NULL,
    first_responded_at_utc      timestamptz     NULL,
    resolved_at_utc             timestamptz     NULL,
    resolution_notes            varchar(4000)   NULL,
    closed_at_utc               timestamptz     NULL,
    cancelled_at_utc            timestamptz     NULL,
    paused_minutes              integer         NOT NULL,
    paused_since_utc            timestamptz     NULL,
    work_order_id               uuid            NULL,
    satisfaction_rating         integer         NULL,
    satisfaction_comment        varchar(2000)   NULL,
    created_at_utc              timestamptz     NOT NULL,
    updated_at_utc              timestamptz     NULL,
    CONSTRAINT fk_service_requests_site        FOREIGN KEY (site_id)             REFERENCES sites (id)              ON DELETE RESTRICT,
    CONSTRAINT fk_service_requests_location_same_site FOREIGN KEY (location_id, site_id) REFERENCES locations (id, site_id) ON DELETE RESTRICT,
    CONSTRAINT fk_service_requests_asset       FOREIGN KEY (asset_id)            REFERENCES assets (id)             ON DELETE RESTRICT,
    CONSTRAINT fk_service_requests_category    FOREIGN KEY (category_id)         REFERENCES request_categories (id) ON DELETE RESTRICT,
    CONSTRAINT fk_service_requests_requester   FOREIGN KEY (requester_user_id)   REFERENCES users (id)              ON DELETE SET NULL,
    CONSTRAINT fk_service_requests_assigned_to FOREIGN KEY (assigned_to_user_id) REFERENCES users (id)              ON DELETE SET NULL,
    CONSTRAINT fk_service_requests_work_order  FOREIGN KEY (work_order_id)       REFERENCES work_orders (id)        ON DELETE SET NULL,
    CONSTRAINT ck_service_requests_status_range   CHECK (status BETWEEN 0 AND 7),
    CONSTRAINT ck_service_requests_priority_range CHECK (priority BETWEEN 0 AND 3),
    CONSTRAINT ck_service_requests_paused_minutes_non_negative CHECK (paused_minutes >= 0),
    CONSTRAINT ck_service_requests_rating_range CHECK (satisfaction_rating IS NULL OR satisfaction_rating BETWEEN 1 AND 5),
    CONSTRAINT ck_service_requests_resolved_has_date CHECK (status NOT IN (5, 6) OR resolved_at_utc IS NOT NULL),
    -- Paused exactly when waiting on the requester or on parts.
    CONSTRAINT ck_service_requests_paused_when_waiting CHECK ((status IN (3, 4)) = (paused_since_utc IS NOT NULL))
);

CREATE UNIQUE INDEX ix_service_requests_number            ON service_requests (number);
CREATE INDEX ix_service_requests_site_id_status           ON service_requests (site_id, status);
CREATE INDEX ix_service_requests_requester_created        ON service_requests (requester_user_id, created_at_utc);
CREATE INDEX ix_service_requests_assigned_to_status       ON service_requests (assigned_to_user_id, status);
CREATE INDEX ix_service_requests_status_resolution_due    ON service_requests (status, resolution_due_at_utc);
CREATE INDEX ix_service_requests_category_id              ON service_requests (category_id);
CREATE INDEX ix_service_requests_asset_id                 ON service_requests (asset_id);
CREATE INDEX ix_service_requests_location_id              ON service_requests (location_id, site_id);
CREATE INDEX ix_service_requests_work_order_id            ON service_requests (work_order_id);

CREATE TABLE request_comments (
    id                      uuid            PRIMARY KEY,
    service_request_id      uuid            NOT NULL,
    author_user_id          uuid            NULL,
    actor_email             varchar(256)    NULL,
    body                    varchar(4000)   NOT NULL,
    -- Never shown to the requester.
    is_internal             boolean         NOT NULL,
    created_at_utc          timestamptz     NOT NULL,
    CONSTRAINT fk_request_comments_service_request FOREIGN KEY (service_request_id) REFERENCES service_requests (id) ON DELETE CASCADE,
    CONSTRAINT fk_request_comments_author          FOREIGN KEY (author_user_id)     REFERENCES users (id)            ON DELETE SET NULL
);

CREATE INDEX ix_request_comments_request_id_created_at_utc ON request_comments (service_request_id, created_at_utc);
CREATE INDEX ix_request_comments_author_user_id            ON request_comments (author_user_id);

-- Escalation runs both ways.
ALTER TABLE work_orders
    ADD CONSTRAINT fk_work_orders_service_request
    FOREIGN KEY (service_request_id) REFERENCES service_requests (id) ON DELETE SET NULL;

-- =====================================================================
--  Sprints 6 and 7 — Compliance and Space
-- =====================================================================

-- A recurring statutory duty. Status is computed from next_due_on and
-- last_outcome, never stored; only an attestation moves either.
CREATE TABLE compliance_obligations (
    id                      uuid            PRIMARY KEY,
    code                    varchar(64)     NOT NULL,
    title                   varchar(200)    NOT NULL,
    description             varchar(4000)   NULL,
    regime                  varchar(100)    NOT NULL,
    reference               varchar(200)    NULL,
    site_id                 uuid            NOT NULL,
    asset_id                uuid            NULL,
    owner_user_id           uuid            NULL,
    interval_unit           smallint        NOT NULL,
    interval_value          integer         NOT NULL,
    next_due_on             date            NOT NULL,
    last_outcome            smallint        NULL,
    last_performed_on       date            NULL,
    is_active               boolean         NOT NULL,
    created_at_utc          timestamptz     NOT NULL,
    updated_at_utc          timestamptz     NULL,
    CONSTRAINT fk_compliance_obligations_site  FOREIGN KEY (site_id)       REFERENCES sites (id)  ON DELETE RESTRICT,
    CONSTRAINT fk_compliance_obligations_asset FOREIGN KEY (asset_id)      REFERENCES assets (id) ON DELETE RESTRICT,
    CONSTRAINT fk_compliance_obligations_owner FOREIGN KEY (owner_user_id) REFERENCES users (id)  ON DELETE SET NULL,
    CONSTRAINT ck_compliance_obligations_interval_unit_range CHECK (interval_unit BETWEEN 0 AND 3),
    CONSTRAINT ck_compliance_obligations_interval_positive CHECK (interval_value > 0),
    CONSTRAINT ck_compliance_obligations_last_outcome_range CHECK (last_outcome IS NULL OR last_outcome BETWEEN 0 AND 2),
    CONSTRAINT ck_compliance_obligations_outcome_has_date CHECK ((last_outcome IS NULL) = (last_performed_on IS NULL))
);

CREATE UNIQUE INDEX ix_compliance_obligations_code               ON compliance_obligations (code);
CREATE INDEX ix_compliance_obligations_site_id_next_due_on       ON compliance_obligations (site_id, next_due_on);
CREATE INDEX ix_compliance_obligations_asset_id                  ON compliance_obligations (asset_id);
CREATE INDEX ix_compliance_obligations_owner_user_id             ON compliance_obligations (owner_user_id);

-- Evidence. Append-only, and never deleted with its obligation.
CREATE TABLE compliance_attestations (
    id                      uuid            PRIMARY KEY,
    obligation_id           uuid            NOT NULL,
    performed_on            date            NOT NULL,
    outcome                 smallint        NOT NULL,
    performed_by            varchar(200)    NULL,
    evidence_reference      varchar(200)    NULL,
    notes                   varchar(4000)   NULL,
    work_order_id           uuid            NULL,
    attested_by_user_id     uuid            NULL,
    actor_email             varchar(256)    NULL,
    attested_at_utc         timestamptz     NOT NULL,
    CONSTRAINT fk_compliance_attestations_obligation  FOREIGN KEY (obligation_id)       REFERENCES compliance_obligations (id) ON DELETE RESTRICT,
    CONSTRAINT fk_compliance_attestations_work_order  FOREIGN KEY (work_order_id)       REFERENCES work_orders (id)            ON DELETE SET NULL,
    CONSTRAINT fk_compliance_attestations_attested_by FOREIGN KEY (attested_by_user_id) REFERENCES users (id)                  ON DELETE SET NULL,
    CONSTRAINT ck_compliance_attestations_outcome_range CHECK (outcome BETWEEN 0 AND 2)
);

CREATE INDEX ix_compliance_attestations_obligation_id_performed_on ON compliance_attestations (obligation_id, performed_on);
CREATE INDEX ix_compliance_attestations_work_order_id              ON compliance_attestations (work_order_id);
CREATE INDEX ix_compliance_attestations_attested_by_user_id        ON compliance_attestations (attested_by_user_id);

CREATE TABLE workspaces (
    id                      uuid            PRIMARY KEY,
    site_id                 uuid            NOT NULL,
    location_id             uuid            NOT NULL,
    code                    varchar(64)     NOT NULL,
    name                    varchar(200)    NOT NULL,
    type                    smallint        NOT NULL,
    capacity                integer         NOT NULL,
    is_active               boolean         NOT NULL,
    created_at_utc          timestamptz     NOT NULL,
    updated_at_utc          timestamptz     NULL,
    CONSTRAINT fk_workspaces_site FOREIGN KEY (site_id) REFERENCES sites (id) ON DELETE RESTRICT,
    CONSTRAINT fk_workspaces_location_same_site FOREIGN KEY (location_id, site_id) REFERENCES locations (id, site_id) ON DELETE RESTRICT,
    CONSTRAINT ck_workspaces_type_range CHECK (type BETWEEN 0 AND 4),
    CONSTRAINT ck_workspaces_capacity_positive CHECK (capacity > 0)
);

CREATE UNIQUE INDEX ix_workspaces_site_id_code ON workspaces (site_id, code);
CREATE INDEX ix_workspaces_location_id        ON workspaces (location_id, site_id);

CREATE TABLE space_allocations (
    id                      uuid            PRIMARY KEY,
    workspace_id            uuid            NOT NULL,
    user_id                 uuid            NULL,
    team                    varchar(150)    NULL,
    starts_on               date            NOT NULL,
    ends_on                 date            NULL,
    notes                   varchar(400)    NULL,
    created_at_utc          timestamptz     NOT NULL,
    CONSTRAINT fk_space_allocations_workspace FOREIGN KEY (workspace_id) REFERENCES workspaces (id) ON DELETE RESTRICT,
    CONSTRAINT fk_space_allocations_user      FOREIGN KEY (user_id)      REFERENCES users (id)      ON DELETE SET NULL,
    CONSTRAINT ck_space_allocations_dates_ordered CHECK (ends_on IS NULL OR ends_on >= starts_on),
    CONSTRAINT ck_space_allocations_has_holder CHECK (user_id IS NOT NULL OR team IS NOT NULL)
);

CREATE INDEX ix_space_allocations_workspace_id_starts_on ON space_allocations (workspace_id, starts_on);
CREATE INDEX ix_space_allocations_user_id                ON space_allocations (user_id);

CREATE TABLE occupancy_readings (
    id                      bigint          GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    site_id                 uuid            NOT NULL,
    location_id             uuid            NOT NULL,
    observed_at_utc         timestamptz     NOT NULL,
    occupants               integer         NOT NULL,
    source                  smallint        NOT NULL,
    recorded_by_user_id     uuid            NULL,
    created_at_utc          timestamptz     NOT NULL,
    CONSTRAINT fk_occupancy_readings_location_same_site FOREIGN KEY (location_id, site_id) REFERENCES locations (id, site_id) ON DELETE CASCADE,
    CONSTRAINT fk_occupancy_readings_recorded_by FOREIGN KEY (recorded_by_user_id) REFERENCES users (id) ON DELETE SET NULL,
    CONSTRAINT ck_occupancy_readings_occupants_non_negative CHECK (occupants >= 0),
    CONSTRAINT ck_occupancy_readings_source_range CHECK (source BETWEEN 0 AND 2)
);

-- A reading delivered twice must not count twice.
CREATE UNIQUE INDEX ix_occupancy_readings_location_id_observed_at ON occupancy_readings (location_id, observed_at_utc);
CREATE INDEX ix_occupancy_readings_site_id_observed_at            ON occupancy_readings (site_id, observed_at_utc);
CREATE INDEX ix_occupancy_readings_recorded_by_user_id            ON occupancy_readings (recorded_by_user_id);

COMMIT;
