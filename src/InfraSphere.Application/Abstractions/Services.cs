using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Assets;
using InfraSphere.Application.DTOs.Auth;
using InfraSphere.Application.DTOs.Compliance;
using InfraSphere.Application.DTOs.Helpdesk;
using InfraSphere.Application.DTOs.Maintenance;
using InfraSphere.Application.DTOs.Roles;
using InfraSphere.Application.DTOs.Sites;
using InfraSphere.Application.DTOs.Space;
using InfraSphere.Application.DTOs.Users;
using InfraSphere.Application.DTOs.Vendors;

using InfraSphere.Domain.Enums;

namespace InfraSphere.Application.Abstractions;

/// <summary>
/// Everything the authentication endpoints do. No method throws for an expected failure;
/// they all report it through <see cref="Result"/>.
/// </summary>
public interface IAuthService
{
    Task<Result<RegisterResponse>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);

    Task<Result<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Exchanges a refresh token for a new pair. The presented token is always revoked,
    /// whether or not the exchange succeeds.
    /// </summary>
    Task<Result<AuthResponse>> RefreshAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default);

    Task<Result> LogoutAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default);

    /// <summary>Signs the user out everywhere by revoking every refresh token they hold.</summary>
    Task<Result> LogoutEverywhereAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Always reports success, whether or not the address is known — see
    /// <see cref="MessageResponse"/>.
    /// </summary>
    Task<Result<MessageResponse>> ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken cancellationToken = default);

    Task<Result<MessageResponse>> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default);

    Task<Result<MessageResponse>> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken cancellationToken = default);

    Task<Result<CurrentUserResponse>> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken = default);
}

public interface IUserService
{
    Task<Result<PagedResult<UserSummaryResponse>>> SearchAsync(UserSearchQuery query, CancellationToken cancellationToken = default);

    Task<Result<UserDetailResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Result<UserDetailResponse>> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken = default);

    Task<Result<UserDetailResponse>> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken cancellationToken = default);

    Task<Result<UserDetailResponse>> UpdateStatusAsync(Guid id, UpdateUserStatusRequest request, CancellationToken cancellationToken = default);

    Task<Result<UserDetailResponse>> AssignRolesAsync(Guid id, AssignRolesRequest request, CancellationToken cancellationToken = default);
}

public interface IRoleService
{
    Task<Result<IReadOnlyList<RoleSummaryResponse>>> ListAsync(CancellationToken cancellationToken = default);

    Task<Result<RoleDetailResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Result<RoleDetailResponse>> CreateAsync(CreateRoleRequest request, CancellationToken cancellationToken = default);

    Task<Result<RoleDetailResponse>> UpdateAsync(Guid id, UpdateRoleRequest request, CancellationToken cancellationToken = default);

    Task<Result<RoleDetailResponse>> UpdatePermissionsAsync(Guid id, UpdateRolePermissionsRequest request, CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<PermissionModuleResponse>>> ListPermissionsAsync(CancellationToken cancellationToken = default);
}

/// <summary>Resolves the sites the current caller may act on. One lookup per request.</summary>
public interface ISiteScopeProvider
{
    Task<SiteScope> GetCurrentAsync(CancellationToken cancellationToken = default);
}

public interface ISiteService
{
    /// <summary>Every site, for administration.</summary>
    Task<Result<IReadOnlyList<SiteResponse>>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>The active sites in the caller's scope — what a site picker offers.</summary>
    Task<Result<IReadOnlyList<SiteResponse>>> ListAccessibleAsync(CancellationToken cancellationToken = default);

    Task<Result<SiteResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Result<SiteResponse>> CreateAsync(CreateSiteRequest request, CancellationToken cancellationToken = default);

    Task<Result<SiteResponse>> UpdateAsync(Guid id, UpdateSiteRequest request, CancellationToken cancellationToken = default);
}

public interface IAssetCategoryService
{
    Task<Result<IReadOnlyList<AssetCategoryResponse>>> ListAsync(bool includeInactive, CancellationToken cancellationToken = default);

    Task<Result<AssetCategoryResponse>> CreateAsync(CreateAssetCategoryRequest request, CancellationToken cancellationToken = default);

    Task<Result<AssetCategoryResponse>> UpdateAsync(Guid id, UpdateAssetCategoryRequest request, CancellationToken cancellationToken = default);
}

public interface ILocationService
{
    Task<Result<IReadOnlyList<LocationResponse>>> ListAsync(Guid siteId, bool includeInactive, CancellationToken cancellationToken = default);

    Task<Result<LocationResponse>> CreateAsync(Guid siteId, CreateLocationRequest request, CancellationToken cancellationToken = default);

    Task<Result<LocationResponse>> UpdateAsync(Guid siteId, Guid id, UpdateLocationRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// The asset register. Every method applies the caller's site scope: an asset outside it
/// is reported as not found.
/// </summary>
public interface IAssetService
{
    Task<Result<PagedResult<AssetSummaryResponse>>> SearchAsync(AssetSearchQuery query, CancellationToken cancellationToken = default);

    Task<Result<AssetDetailResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<AssetLifecycleEventResponse>>> GetHistoryAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Result<AssetDetailResponse>> CreateAsync(CreateAssetRequest request, CancellationToken cancellationToken = default);

    Task<Result<AssetDetailResponse>> UpdateAsync(Guid id, UpdateAssetRequest request, CancellationToken cancellationToken = default);

    Task<Result<AssetDetailResponse>> ChangeStatusAsync(Guid id, ChangeAssetStatusRequest request, CancellationToken cancellationToken = default);

    Task<Result<AssetDetailResponse>> MoveAsync(Guid id, MoveAssetRequest request, CancellationToken cancellationToken = default);

    Task<Result<AssetDetailResponse>> RetireAsync(Guid id, RetireAssetRequest request, CancellationToken cancellationToken = default);

    Task<Result<AssetDetailResponse>> DisposeAsync(Guid id, RetireAssetRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Work orders and the state machine that moves them. Every transition is permission-
/// checked by the endpoint and rule-checked here: who may act, in what state, and with
/// what evidence.
/// </summary>
public interface IWorkOrderService
{
    Task<Result<PagedResult<WorkOrderSummaryResponse>>> SearchAsync(WorkOrderSearchQuery query, CancellationToken cancellationToken = default);

    Task<Result<WorkOrderDetailResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Result<WorkOrderDetailResponse>> CreateAsync(CreateWorkOrderRequest request, CancellationToken cancellationToken = default);

    Task<Result<WorkOrderDetailResponse>> UpdateAsync(Guid id, UpdateWorkOrderRequest request, CancellationToken cancellationToken = default);

    Task<Result<WorkOrderDetailResponse>> ApplyAsync(Guid id, WorkOrderAction action, WorkOrderActionRequest request, CancellationToken cancellationToken = default);

    Task<Result<WorkOrderDetailResponse>> AddLogAsync(Guid id, AddWorkOrderLogRequest request, CancellationToken cancellationToken = default);

    Task<Result<WorkOrderDetailResponse>> SetTaskDoneAsync(Guid id, Guid taskId, bool isDone, CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<AssigneeResponse>>> ListAssigneesAsync(Guid siteId, CancellationToken cancellationToken = default);
}

public interface IMaintenancePlanService
{
    Task<Result<IReadOnlyList<MaintenancePlanResponse>>> ListAsync(Guid? siteId, CancellationToken cancellationToken = default);

    Task<Result<MaintenancePlanResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Result<MaintenancePlanResponse>> CreateAsync(CreateMaintenancePlanRequest request, CancellationToken cancellationToken = default);

    Task<Result<MaintenancePlanResponse>> UpdateAsync(Guid id, UpdateMaintenancePlanRequest request, CancellationToken cancellationToken = default);

    /// <summary>Raises the work that has fallen due, for plans in the caller's scope. The scheduler does the same for every site.</summary>
    Task<Result<PpmGenerationResponse>> GenerateDueAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Raises preventive work orders for plans that have fallen due. Idempotent: running it
/// twice for the same moment raises nothing the second time.
/// </summary>
public interface IPpmGenerator
{
    Task<PpmGenerationResponse> GenerateAsync(DateTime utcNow, SiteScope scope, CancellationToken cancellationToken = default);
}

public interface IVendorService
{
    Task<Result<PagedResult<VendorSummaryResponse>>> SearchAsync(VendorSearchQuery query, CancellationToken cancellationToken = default);

    Task<Result<VendorDetailResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Vendors that may be given work today: active, with insurance in date.</summary>
    Task<Result<IReadOnlyList<AssignableVendorResponse>>> ListAssignableAsync(CancellationToken cancellationToken = default);

    Task<Result<VendorDetailResponse>> CreateAsync(CreateVendorRequest request, CancellationToken cancellationToken = default);

    Task<Result<VendorDetailResponse>> UpdateAsync(Guid id, UpdateVendorRequest request, CancellationToken cancellationToken = default);

    Task<Result<VendorDetailResponse>> AddContactAsync(Guid vendorId, VendorContactRequest request, CancellationToken cancellationToken = default);

    Task<Result<VendorDetailResponse>> UpdateContactAsync(Guid vendorId, Guid contactId, VendorContactRequest request, CancellationToken cancellationToken = default);

    Task<Result<VendorDetailResponse>> RemoveContactAsync(Guid vendorId, Guid contactId, CancellationToken cancellationToken = default);

    Task<Result<ContractResponse>> CreateContractAsync(Guid vendorId, CreateContractRequest request, CancellationToken cancellationToken = default);

    Task<Result<ContractResponse>> UpdateContractAsync(Guid contractId, UpdateContractRequest request, CancellationToken cancellationToken = default);

    Task<Result<ContractResponse>> TerminateContractAsync(Guid contractId, TerminateContractRequest request, CancellationToken cancellationToken = default);

    Task<Result<VendorEvaluationResponse>> EvaluateAsync(Guid vendorId, CreateVendorEvaluationRequest request, CancellationToken cancellationToken = default);

    Task<Result<VendorPerformanceResponse>> GetPerformanceAsync(Guid vendorId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken = default);
}

/// <summary>
/// Helpdesk tickets. The helpdesk sees tickets in its site scope; everyone else sees the
/// tickets they raised.
/// </summary>
public interface IServiceRequestService
{
    Task<Result<PagedResult<ServiceRequestSummaryResponse>>> SearchAsync(ServiceRequestSearchQuery query, CancellationToken cancellationToken = default);

    Task<Result<ServiceRequestDetailResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Every active site — where a ticket may be raised. Not scoped: anyone may report a problem anywhere.</summary>
    Task<Result<IReadOnlyList<HelpdeskSiteResponse>>> ListSitesAsync(CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<HelpdeskSiteResponse>>> ListLocationsAsync(Guid siteId, CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<AssigneeResponse>>> ListAgentsAsync(Guid siteId, CancellationToken cancellationToken = default);

    Task<Result<ServiceRequestDetailResponse>> CreateAsync(CreateServiceRequestRequest request, CancellationToken cancellationToken = default);

    Task<Result<ServiceRequestDetailResponse>> ApplyAsync(Guid id, ServiceRequestAction action, ServiceRequestActionRequest request, CancellationToken cancellationToken = default);

    Task<Result<ServiceRequestDetailResponse>> AddCommentAsync(Guid id, AddRequestCommentRequest request, CancellationToken cancellationToken = default);

    Task<Result<ServiceRequestDetailResponse>> RateAsync(Guid id, RateServiceRequestRequest request, CancellationToken cancellationToken = default);

    /// <summary>Raises a work order from the ticket. Completing that work order resolves the ticket.</summary>
    Task<Result<ServiceRequestDetailResponse>> EscalateAsync(Guid id, EscalateServiceRequestRequest request, CancellationToken cancellationToken = default);
}

public interface IHelpdeskConfigurationService
{
    Task<Result<IReadOnlyList<RequestCategoryResponse>>> ListCategoriesAsync(bool includeInactive, CancellationToken cancellationToken = default);

    Task<Result<RequestCategoryResponse>> CreateCategoryAsync(RequestCategoryRequest request, CancellationToken cancellationToken = default);

    Task<Result<RequestCategoryResponse>> UpdateCategoryAsync(Guid id, RequestCategoryRequest request, CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<SlaPolicyResponse>>> ListPoliciesAsync(CancellationToken cancellationToken = default);

    Task<Result<SlaPolicyResponse>> CreatePolicyAsync(SlaPolicyRequest request, CancellationToken cancellationToken = default);

    Task<Result<SlaPolicyResponse>> UpdatePolicyAsync(Guid id, SlaPolicyRequest request, CancellationToken cancellationToken = default);

    Task<Result> DeletePolicyAsync(Guid id, CancellationToken cancellationToken = default);
}

public interface IHelpdeskHousekeeping
{
    /// <summary>Closes resolved tickets older than the auto-close window. Returns how many.</summary>
    Task<int> CloseResolvedAsync(DateTime utcNow, CancellationToken cancellationToken = default);
}

public interface IComplianceService
{
    Task<Result<PagedResult<ObligationSummaryResponse>>> SearchAsync(ObligationSearchQuery query, CancellationToken cancellationToken = default);

    /// <summary>Counts by status, overall and per site and regime, within the caller's scope.</summary>
    Task<Result<ComplianceSummaryResponse>> SummariseAsync(CancellationToken cancellationToken = default);

    Task<Result<ObligationDetailResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Result<ObligationDetailResponse>> CreateAsync(CreateObligationRequest request, CancellationToken cancellationToken = default);

    Task<Result<ObligationDetailResponse>> UpdateAsync(Guid id, UpdateObligationRequest request, CancellationToken cancellationToken = default);

    /// <summary>Records a check and its evidence. A pass moves the next due date; a fail can raise a corrective work order.</summary>
    Task<Result<ObligationDetailResponse>> AttestAsync(Guid id, RecordAttestationRequest request, CancellationToken cancellationToken = default);

    /// <summary>The platform audit trail. Not site-scoped: it is a security record, gated by <c>audit.read</c>.</summary>
    Task<Result<PagedResult<AuditLogResponse>>> SearchAuditTrailAsync(AuditSearchQuery query, CancellationToken cancellationToken = default);
}

public interface ISpaceService
{
    Task<Result<IReadOnlyList<WorkspaceResponse>>> ListWorkspacesAsync(Guid siteId, Guid? locationId, CancellationToken cancellationToken = default);

    Task<Result<WorkspaceResponse>> GetWorkspaceAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<AllocationResponse>>> ListAllocationsAsync(Guid workspaceId, CancellationToken cancellationToken = default);

    Task<Result<WorkspaceResponse>> CreateWorkspaceAsync(CreateWorkspaceRequest request, CancellationToken cancellationToken = default);

    Task<Result<WorkspaceResponse>> UpdateWorkspaceAsync(Guid id, UpdateWorkspaceRequest request, CancellationToken cancellationToken = default);

    Task<Result<WorkspaceResponse>> AllocateAsync(Guid workspaceId, AllocateWorkspaceRequest request, CancellationToken cancellationToken = default);

    Task<Result<WorkspaceResponse>> EndAllocationAsync(Guid workspaceId, Guid allocationId, EndAllocationRequest request, CancellationToken cancellationToken = default);

    Task<Result> RecordOccupancyAsync(RecordOccupancyRequest request, CancellationToken cancellationToken = default);

    Task<Result<UtilisationResponse>> GetUtilisationAsync(Guid siteId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken = default);
}
