using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Auth;
using InfraSphere.Application.DTOs.Roles;
using InfraSphere.Application.DTOs.Users;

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
