namespace InfraSphere.Domain.Constants;

/// <summary>
/// The roles InfraSphere ships with, and the permissions each one starts life holding.
/// </summary>
/// <remarks>
/// These are starting points, not a straitjacket: an administrator with
/// <c>roles.manage_permissions</c> can re-permission any of them at runtime, and the
/// seeder deliberately does not reset those edits on the next startup. It only creates
/// roles that are missing and grants permissions to a role the first time that role is
/// created — see <c>DatabaseSeeder</c>.
/// </remarks>
public static class SystemRoles
{
    public const string SystemAdministrator = "System Administrator";
    public const string FacilityManager = "Facility Manager";
    public const string MaintenanceSupervisor = "Maintenance Supervisor";
    public const string Technician = "Technician";
    public const string VendorCoordinator = "Vendor Coordinator";
    public const string VendorUser = "Vendor User";
    public const string HelpdeskAgent = "Helpdesk Agent";
    public const string Requester = "Requester";
    public const string ComplianceOfficer = "Compliance Officer";
    public const string ReadOnlyAuditor = "Read Only Auditor";

    /// <summary>A seeded role: its name, help text, and the permissions granted at creation.</summary>
    public sealed record Definition(string Name, string Description, IReadOnlyList<string> Permissions);

    /// <summary>
    /// Granted to <see cref="SystemAdministrator"/>. Expanded to the full catalogue at seed
    /// time rather than listed here, so a new permission is never accidentally withheld
    /// from the one role that must always be able to grant it.
    /// </summary>
    public static readonly IReadOnlyList<string> AllPermissions =
        Permissions.All.Select(p => p.Name).ToList();

    public static IReadOnlyList<Definition> All { get; } = new List<Definition>
    {
        new(SystemAdministrator,
            "Full control of the platform, including users, roles and configuration",
            AllPermissions),

        new(FacilityManager,
            "Owns one or more sites end to end across every operational module",
            new[]
            {
                Permissions.Platform.GlobalScope,
                Permissions.Users.Read,
                Permissions.Sites.Read,
                Permissions.Sites.Manage,
                Permissions.Audit.Read,
                Permissions.Assets.Read,
                Permissions.Assets.Create,
                Permissions.Assets.Update,
                Permissions.Assets.Retire,
                Permissions.Assets.Transfer,
                Permissions.Assets.ManageCategories,
                Permissions.Maintenance.Read,
                Permissions.Maintenance.Create,
                Permissions.Maintenance.Assign,
                Permissions.Maintenance.Complete,
                Permissions.Maintenance.Approve,
                Permissions.Maintenance.ManagePpm,
                Permissions.Vendors.Read,
                Permissions.Vendors.ManageContracts,
                Permissions.Vendors.Evaluate,
                Permissions.Helpdesk.Read,
                Permissions.Helpdesk.Assign,
                Permissions.Helpdesk.Resolve,
                Permissions.Compliance.Read,
                Permissions.Compliance.Manage,
                Permissions.Space.Read,
                Permissions.Space.Manage
            }),

        new(MaintenanceSupervisor,
            "Plans, assigns and approves maintenance work",
            new[]
            {
                Permissions.Assets.Read,
                Permissions.Assets.Update,
                Permissions.Maintenance.Read,
                Permissions.Maintenance.Create,
                Permissions.Maintenance.Assign,
                Permissions.Maintenance.Complete,
                Permissions.Maintenance.Approve,
                Permissions.Maintenance.ManagePpm,
                Permissions.Vendors.Read,
                Permissions.Helpdesk.Read,
                Permissions.Helpdesk.Assign
            }),

        new(Technician,
            "Executes assigned work orders and updates asset records",
            new[]
            {
                Permissions.Assets.Read,
                Permissions.Assets.Update,
                Permissions.Maintenance.Read,
                Permissions.Maintenance.Complete,
                Permissions.Helpdesk.Read
            }),

        new(VendorCoordinator,
            "Manages vendor onboarding, contracts and performance",
            new[]
            {
                Permissions.Vendors.Read,
                Permissions.Vendors.Create,
                Permissions.Vendors.Update,
                Permissions.Vendors.ManageContracts,
                Permissions.Vendors.Evaluate,
                Permissions.Maintenance.Read,
                Permissions.Maintenance.Assign,
                Permissions.Compliance.Read
            }),

        new(VendorUser,
            "External vendor contact with access limited to their own work",
            new[]
            {
                Permissions.Maintenance.Read,
                Permissions.Maintenance.Complete,
                Permissions.Vendors.Read
            }),

        new(HelpdeskAgent,
            "Triages, assigns and resolves service requests",
            new[]
            {
                Permissions.Helpdesk.Read,
                Permissions.Helpdesk.Create,
                Permissions.Helpdesk.Assign,
                Permissions.Helpdesk.Resolve,
                Permissions.Assets.Read,
                Permissions.Maintenance.Read,
                Permissions.Maintenance.Create
            }),

        new(Requester,
            "Employee who raises service requests and tracks their own tickets",
            new[]
            {
                Permissions.Helpdesk.Create,
                Permissions.Helpdesk.Read
            }),

        new(ComplianceOfficer,
            "Owns compliance obligations, evidence and attestations",
            new[]
            {
                Permissions.Compliance.Read,
                Permissions.Compliance.Manage,
                Permissions.Compliance.Attest,
                Permissions.Assets.Read,
                Permissions.Maintenance.Read,
                Permissions.Vendors.Read,
                Permissions.Audit.Read
            }),

        new(ReadOnlyAuditor,
            "Read-only access across modules for audit purposes",
            new[]
            {
                Permissions.Assets.Read,
                Permissions.Maintenance.Read,
                Permissions.Vendors.Read,
                Permissions.Helpdesk.Read,
                Permissions.Compliance.Read,
                Permissions.Space.Read,
                Permissions.Sites.Read,
                Permissions.Audit.Read
            })
    };

    /// <summary>The role assigned to a self-registered account until an administrator elevates it.</summary>
    public const string DefaultSelfRegistrationRole = Requester;
}
