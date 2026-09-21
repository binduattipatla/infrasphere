namespace InfraSphere.Domain.Constants;

/// <summary>
/// Stable keys written to <c>audit_logs.event_type</c>. Treat them as a published
/// contract: compliance reports and alerting rules match on these strings, so add
/// new keys rather than renaming existing ones.
/// </summary>
public static class AuditEvents
{
    public const string UserRegistered = "auth.user.registered";
    public const string LoginSucceeded = "auth.login.succeeded";
    public const string LoginFailed = "auth.login.failed";
    public const string LoginBlocked = "auth.login.blocked";
    public const string AccountLockedOut = "auth.account.locked_out";
    public const string TokenRefreshed = "auth.token.refreshed";
    public const string TokenReuseDetected = "auth.token.reuse_detected";
    public const string LoggedOut = "auth.logout";

    public const string PasswordResetRequested = "auth.password.reset_requested";
    public const string PasswordResetCompleted = "auth.password.reset_completed";
    public const string PasswordChanged = "auth.password.changed";

    public const string UserCreated = "admin.user.created";
    public const string UserUpdated = "admin.user.updated";
    public const string UserStatusChanged = "admin.user.status_changed";
    public const string UserRolesChanged = "admin.user.roles_changed";

    public const string RoleCreated = "admin.role.created";
    public const string RoleUpdated = "admin.role.updated";
    public const string RoleDeleted = "admin.role.deleted";
    public const string RolePermissionsChanged = "admin.role.permissions_changed";

    public const string SiteCreated = "admin.site.created";
    public const string SiteUpdated = "admin.site.updated";

    // Asset history proper lives in asset_lifecycle_events. These are the subset that
    // security review cares about: a transfer changes who can see an asset, and a
    // retirement or disposal takes it off the books.
    public const string AssetRegistered = "assets.asset.registered";
    public const string AssetTransferred = "assets.asset.transferred";
    public const string AssetRetired = "assets.asset.retired";
    public const string AssetDisposed = "assets.asset.disposed";

    // Maintenance: the sign-offs — who committed money, and who accepted the work.
    public const string WorkOrderApproved = "maintenance.work_order.approved";
    public const string WorkOrderRejected = "maintenance.work_order.rejected";
    public const string WorkOrderVerified = "maintenance.work_order.verified";
    public const string WorkOrderCancelled = "maintenance.work_order.cancelled";
    public const string MaintenancePlanChanged = "maintenance.plan.changed";

    // Vendors: who was onboarded, what was signed, and who was scored how.
    public const string VendorCreated = "vendors.vendor.created";
    public const string VendorUpdated = "vendors.vendor.updated";
    public const string VendorContactLinked = "vendors.contact.account_linked";
    public const string ContractCreated = "vendors.contract.created";
    public const string ContractUpdated = "vendors.contract.updated";
    public const string ContractTerminated = "vendors.contract.terminated";
    public const string VendorEvaluated = "vendors.vendor.evaluated";

    // Helpdesk: how tickets became work, and changes to the promises made to requesters.
    public const string ServiceRequestEscalated = "helpdesk.request.escalated";
    public const string SlaPolicyChanged = "helpdesk.sla_policy.changed";

    // Compliance: the record a regulator asks for.
    public const string ObligationCreated = "compliance.obligation.created";
    public const string ObligationUpdated = "compliance.obligation.updated";
    public const string ObligationAttested = "compliance.obligation.attested";

    // Space: who was given which desk.
    public const string WorkspaceAllocated = "space.workspace.allocated";
    public const string WorkspaceReleased = "space.workspace.released";
}
