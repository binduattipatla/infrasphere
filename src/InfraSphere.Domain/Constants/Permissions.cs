namespace InfraSphere.Domain.Constants;

/// <summary>
/// The complete permission catalogue, named <c>&lt;module&gt;.&lt;action&gt;</c>.
/// </summary>
/// <remarks>
/// This class is the single source of truth. <c>DatabaseSeeder</c> reconciles the
/// <c>permissions</c> table against <see cref="All"/> on every startup — inserting what
/// is missing and refreshing descriptions — so a permission added here appears in the
/// database without a migration, and the two can never drift.
/// </remarks>
public static class Permissions
{
    /// <summary>A permission as it is seeded: its name, owning module and help text.</summary>
    public sealed record Definition(string Name, string Module, string Description);

    public static class Modules
    {
        public const string Platform = "Platform";
        public const string Assets = "Assets";
        public const string Maintenance = "Maintenance";
        public const string Vendors = "Vendors";
        public const string Helpdesk = "Helpdesk";
        public const string Compliance = "Compliance";
        public const string Space = "Space";
    }

    public static class Platform
    {
        /// <summary>Act across every site, bypassing the <c>user_sites</c> scope check.</summary>
        public const string GlobalScope = "platform.global_scope";
    }

    public static class Users
    {
        public const string Read = "users.read";
        public const string Create = "users.create";
        public const string Update = "users.update";
        public const string Deactivate = "users.deactivate";
        public const string AssignRoles = "users.assign_roles";
    }

    public static class Roles
    {
        public const string Read = "roles.read";
        public const string Manage = "roles.manage";
        public const string ManagePermissions = "roles.manage_permissions";
    }

    public static class Sites
    {
        public const string Read = "sites.read";
        public const string Manage = "sites.manage";
    }

    public static class Audit
    {
        public const string Read = "audit.read";
    }

    public static class Assets
    {
        public const string Read = "assets.read";
        public const string Create = "assets.create";
        public const string Update = "assets.update";
        public const string Retire = "assets.retire";
        public const string Transfer = "assets.transfer";

        /// <summary>
        /// The classification tree is estate-wide, so editing it is not tied to any one
        /// site's assets and is kept apart from <see cref="Update"/>.
        /// </summary>
        public const string ManageCategories = "assets.manage_categories";
    }

    public static class Maintenance
    {
        public const string Read = "maintenance.read";
        public const string Create = "maintenance.create";
        public const string Assign = "maintenance.assign";
        public const string Complete = "maintenance.complete";
        public const string Approve = "maintenance.approve";
        public const string ManagePpm = "maintenance.manage_ppm";
    }

    public static class Vendors
    {
        public const string Read = "vendors.read";
        public const string Create = "vendors.create";
        public const string Update = "vendors.update";
        public const string ManageContracts = "vendors.manage_contracts";
        public const string Evaluate = "vendors.evaluate";
    }

    public static class Helpdesk
    {
        public const string Read = "helpdesk.read";
        public const string Create = "helpdesk.create";
        public const string Assign = "helpdesk.assign";
        public const string Resolve = "helpdesk.resolve";
        public const string ManageSla = "helpdesk.manage_sla";
    }

    public static class Compliance
    {
        public const string Read = "compliance.read";
        public const string Manage = "compliance.manage";
        public const string Attest = "compliance.attest";
    }

    public static class Space
    {
        public const string Read = "space.read";
        public const string Manage = "space.manage";
    }

    /// <summary>Every permission the platform recognises, in seed order.</summary>
    public static IReadOnlyList<Definition> All { get; } = new List<Definition>
    {
        new(Platform.GlobalScope,      Modules.Platform,    "Act across every site, bypassing site scoping"),
        new(Users.Read,                Modules.Platform,    "View user accounts"),
        new(Users.Create,              Modules.Platform,    "Create user accounts"),
        new(Users.Update,              Modules.Platform,    "Edit user accounts"),
        new(Users.Deactivate,          Modules.Platform,    "Deactivate or reactivate user accounts"),
        new(Users.AssignRoles,         Modules.Platform,    "Assign and remove roles on a user"),
        new(Roles.Read,                Modules.Platform,    "View roles and their permissions"),
        new(Roles.Manage,              Modules.Platform,    "Create, edit and delete roles"),
        new(Roles.ManagePermissions,   Modules.Platform,    "Change the permissions granted to a role"),
        new(Sites.Read,                Modules.Platform,    "View sites"),
        new(Sites.Manage,              Modules.Platform,    "Create and edit sites"),
        new(Audit.Read,                Modules.Platform,    "Read the audit trail"),

        new(Assets.Read,               Modules.Assets,      "View the asset register"),
        new(Assets.Create,             Modules.Assets,      "Register new assets"),
        new(Assets.Update,             Modules.Assets,      "Edit asset records"),
        new(Assets.Retire,             Modules.Assets,      "Retire or dispose of an asset"),
        new(Assets.Transfer,           Modules.Assets,      "Move an asset between sites or locations"),
        new(Assets.ManageCategories,   Modules.Assets,      "Create and edit asset categories"),

        new(Maintenance.Read,          Modules.Maintenance, "View work orders and maintenance plans"),
        new(Maintenance.Create,        Modules.Maintenance, "Raise work orders"),
        new(Maintenance.Assign,        Modules.Maintenance, "Assign work orders to technicians or vendors"),
        new(Maintenance.Complete,      Modules.Maintenance, "Close out work orders"),
        new(Maintenance.Approve,       Modules.Maintenance, "Approve work orders and their costs"),
        new(Maintenance.ManagePpm,     Modules.Maintenance, "Define planned preventive maintenance schedules"),

        new(Vendors.Read,              Modules.Vendors,     "View vendors and contracts"),
        new(Vendors.Create,            Modules.Vendors,     "Onboard a vendor"),
        new(Vendors.Update,            Modules.Vendors,     "Edit vendor records"),
        new(Vendors.ManageContracts,   Modules.Vendors,     "Create and amend vendor contracts and SLAs"),
        new(Vendors.Evaluate,          Modules.Vendors,     "Record vendor performance evaluations"),

        new(Helpdesk.Read,             Modules.Helpdesk,    "View service requests"),
        new(Helpdesk.Create,           Modules.Helpdesk,    "Raise a service request"),
        new(Helpdesk.Assign,           Modules.Helpdesk,    "Triage and assign service requests"),
        new(Helpdesk.Resolve,          Modules.Helpdesk,    "Resolve and close service requests"),
        new(Helpdesk.ManageSla,        Modules.Helpdesk,    "Configure helpdesk SLA policies"),

        new(Compliance.Read,           Modules.Compliance,  "View compliance obligations and evidence"),
        new(Compliance.Manage,         Modules.Compliance,  "Manage compliance obligations"),
        new(Compliance.Attest,         Modules.Compliance,  "Submit compliance attestations"),

        new(Space.Read,                Modules.Space,       "View floor plans and occupancy"),
        new(Space.Manage,              Modules.Space,       "Manage space allocation and occupancy")
    };

    /// <summary>Fast membership test used to reject unknown permission names before they reach the database.</summary>
    public static IReadOnlySet<string> AllNames { get; } =
        All.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);

    public static bool IsKnown(string permissionName) => AllNames.Contains(permissionName);
}
