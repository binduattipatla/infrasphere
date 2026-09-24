namespace InfraSphere.Application.Common;

/// <summary>
/// Machine-readable failure codes returned in the <c>code</c> field of every error
/// response. The frontend switches on these; the accompanying message is for humans and
/// may be reworded freely, so nothing should ever parse it.
/// </summary>
public static class ErrorCodes
{
    // Authentication
    public const string InvalidCredentials = "auth.invalid_credentials";
    /// <summary>
    /// Reserved. Sign-in never returns it — a locked account answers with
    /// <see cref="InvalidCredentials"/> so the lockout reveals nothing — but the code stays
    /// defined for an authenticated surface that may one day need to report the state.
    /// </summary>
    public const string AccountLockedOut = "auth.account_locked_out";
    public const string AccountNotActive = "auth.account_not_active";
    public const string EmailNotConfirmed = "auth.email_not_confirmed";
    public const string InvalidRefreshToken = "auth.invalid_refresh_token";
    public const string RefreshTokenExpired = "auth.refresh_token_expired";
    public const string RefreshTokenRevoked = "auth.refresh_token_revoked";
    public const string InvalidResetToken = "auth.invalid_reset_token";
    public const string SelfRegistrationDisabled = "auth.self_registration_disabled";

    public const string Unauthenticated = "auth.unauthenticated";
    public const string PermissionDenied = "auth.forbidden";

    // Validation
    public const string InvalidRequest = "validation.invalid_request";
    public const string EmailAlreadyInUse = "validation.email_already_in_use";
    public const string EmployeeNumberAlreadyInUse = "validation.employee_number_already_in_use";
    public const string PasswordDoesNotMeetPolicy = "validation.password_policy";
    public const string PasswordReused = "validation.password_reused";
    public const string UnknownPermission = "validation.unknown_permission";
    public const string RoleNameAlreadyInUse = "validation.role_name_already_in_use";

    public const string SiteCodeAlreadyInUse = "validation.site_code_already_in_use";
    public const string InvalidTimezone = "validation.invalid_timezone";
    public const string AssetTagAlreadyInUse = "validation.asset_tag_already_in_use";
    public const string BarcodeAlreadyInUse = "validation.barcode_already_in_use";
    public const string CategoryCodeAlreadyInUse = "validation.category_code_already_in_use";
    public const string LocationCodeAlreadyInUse = "validation.location_code_already_in_use";
    public const string CurrencyRequired = "validation.currency_required";
    public const string PathTooLong = "validation.path_too_long";

    // Resources
    public const string UserNotFound = "user.not_found";
    public const string RoleNotFound = "role.not_found";
    public const string SiteNotFound = "site.not_found";
    public const string LocationNotFound = "site.location_not_found";
    public const string AssetNotFound = "asset.not_found";
    public const string CategoryNotFound = "asset.category_not_found";

    // Asset rules
    /// <summary>
    /// The caller holds the permission but not for this site. Reads of an asset outside
    /// the caller's scope answer <see cref="AssetNotFound"/> instead, so scope does not
    /// reveal what exists elsewhere; this code is for a write that names a site.
    /// </summary>
    public const string SiteOutOfScope = "site.out_of_scope";
    public const string SiteInactive = "site.inactive";
    public const string LocationInactive = "site.location_inactive";
    public const string CategoryInactive = "asset.category_inactive";
    public const string LocationInOtherSite = "asset.location_in_other_site";
    public const string InvalidParentAsset = "asset.invalid_parent";
    public const string AssetIsRetired = "asset.retired";
    public const string HasActiveComponents = "asset.has_active_components";
    public const string NoChange = "asset.no_change";
    public const string InvalidStatusTransition = Domain.Entities.Asset.InvalidStatusTransitionCode;
    public const string AssetAlreadyRetired = Domain.Entities.Asset.AlreadyRetiredCode;
    public const string AssetAlreadyDisposed = Domain.Entities.Asset.AlreadyDisposedCode;

    // Maintenance
    public const string WorkOrderNotFound = "work_order.not_found";
    public const string WorkOrderInvalidTransition = Domain.Entities.WorkOrder.InvalidTransitionCode;
    public const string WorkOrderApprovalRequired = "work_order.approval_required";
    public const string WorkOrderNotAssignee = "work_order.not_assignee";
    public const string WorkOrderSelfVerification = "work_order.self_verification";
    public const string WorkOrderTasksIncomplete = "work_order.tasks_incomplete";
    public const string WorkOrderNotEditable = "work_order.not_editable";
    public const string WorkOrderInvalidAssignee = "work_order.invalid_assignee";
    public const string ReasonRequired = "validation.reason_required";
    public const string MaintenancePlanNotFound = "maintenance_plan.not_found";
    public const string MaintenancePlanInvalidTarget = "maintenance_plan.invalid_target";

    // Vendors
    public const string VendorNotFound = "vendor.not_found";
    public const string VendorNotAssignable = "vendor.not_assignable";
    public const string VendorCodeAlreadyInUse = "validation.vendor_code_already_in_use";
    public const string VendorContactNotFound = "vendor.contact_not_found";
    public const string AccountLinkedToAnotherVendor = "vendor.account_linked_elsewhere";
    public const string ContractNotFound = "contract.not_found";
    public const string ContractReferenceAlreadyInUse = "validation.contract_reference_already_in_use";
    public const string ContractAlreadyTerminated = "contract.already_terminated";
    public const string InvalidDateRange = "validation.invalid_date_range";
    public const string DuplicateServiceLevel = "validation.duplicate_service_level";

    // Helpdesk
    public const string ServiceRequestNotFound = "service_request.not_found";
    public const string ServiceRequestInvalidTransition = Domain.Entities.ServiceRequest.InvalidTransitionCode;
    public const string ServiceRequestNotAssignee = "service_request.not_assignee";
    public const string ServiceRequestInvalidAssignee = "service_request.invalid_assignee";
    public const string ServiceRequestAlreadyEscalated = "service_request.already_escalated";
    public const string InternalCommentNotAllowed = "service_request.internal_comment_not_allowed";
    public const string RequestCategoryNotFound = "request_category.not_found";
    public const string RequestCategoryInactive = "request_category.inactive";
    public const string RequestCategoryCodeAlreadyInUse = "validation.request_category_code_already_in_use";
    public const string SlaPolicyNotFound = "sla_policy.not_found";
    public const string SlaPolicyAlreadyExists = "validation.sla_policy_already_exists";

    // Compliance
    public const string ObligationNotFound = "compliance.obligation_not_found";
    public const string ObligationCodeAlreadyInUse = "validation.obligation_code_already_in_use";
    public const string AttestationInFuture = "compliance.attestation_in_future";

    // Space
    public const string WorkspaceNotFound = "space.workspace_not_found";
    public const string WorkspaceCodeAlreadyInUse = "validation.workspace_code_already_in_use";
    public const string WorkspaceInactive = "space.workspace_inactive";
    public const string WorkspaceFull = "space.workspace_full";
    public const string AllocationNotFound = "space.allocation_not_found";
    public const string AllocationHolderRequired = "validation.allocation_holder_required";
    public const string DuplicateReading = "space.duplicate_reading";

    // Rules
    public const string SystemRoleImmutable = "role.system_role_immutable";
    public const string RoleInUse = "role.in_use";
    public const string CannotModifySelf = "user.cannot_modify_self";
    public const string LastAdministrator = "user.last_administrator";

    // Request-level failures raised by the HTTP pipeline rather than by a service
    public const string RouteNotFound = "request.not_found";
    public const string MethodNotAllowed = "request.method_not_allowed";
    public const string UnsupportedMediaType = "request.unsupported_media_type";
    public const string PayloadTooLarge = "request.payload_too_large";
    public const string BadRequest = "request.bad_request";
    public const string RequestFailed = "request.failed";

    // Faults
    public const string UniqueViolation = "conflict.unique_violation";
    public const string ForeignKeyViolation = "conflict.foreign_key_violation";
    public const string ConstraintViolation = "conflict.constraint_violation";
    public const string ConcurrentUpdate = "conflict.concurrent_update";
    public const string DatabaseUnavailable = "dependency.database_unavailable";
    public const string DependencyTimeout = "dependency.timeout";
    public const string UnexpectedError = "server.unexpected_error";
}
