using System.ComponentModel.DataAnnotations;
using InfraSphere.Application.Common;

namespace InfraSphere.Application.DTOs.Roles;

public sealed record RoleSummaryResponse
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public string? Description { get; init; }

    public bool IsSystemRole { get; init; }

    public int UserCount { get; init; }

    public int PermissionCount { get; init; }
}

public sealed record RoleDetailResponse
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public string? Description { get; init; }

    public bool IsSystemRole { get; init; }

    public int UserCount { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime? UpdatedAtUtc { get; init; }

    public IReadOnlyList<string> Permissions { get; init; } = Array.Empty<string>();
}

public sealed record CreateRoleRequest
{
    [Required, StringLength(100, MinimumLength = 2)]
    public string Name { get; init; } = string.Empty;

    [StringLength(400)]
    public string? Description { get; init; }

    [StringItems(maxItems: 500, maxItemLength: 150)]
    public IReadOnlyList<string> Permissions { get; init; } = Array.Empty<string>();
}

public sealed record UpdateRoleRequest
{
    [Required, StringLength(100, MinimumLength = 2)]
    public string Name { get; init; } = string.Empty;

    [StringLength(400)]
    public string? Description { get; init; }
}

public sealed record UpdateRolePermissionsRequest
{
    /// <summary>
    /// The role's complete permission set after the call. Names not present are revoked,
    /// so the client sends the desired end state rather than a patch.
    /// </summary>
    /// <remarks>
    /// No default, for the same reason as <c>AssignRolesRequest.Roles</c>: an omitted
    /// field must be refused, not read as "revoke everything".
    /// </remarks>
    [Required, StringItems(maxItems: 500, maxItemLength: 150)]
    public IReadOnlyList<string> Permissions { get; init; } = null!;
}

/// <summary>A permission as offered in the admin permission picker.</summary>
public sealed record PermissionResponse
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public string Module { get; init; } = string.Empty;

    public string? Description { get; init; }
}

/// <summary>Permissions grouped by owning module, which is how the picker renders them.</summary>
public sealed record PermissionModuleResponse
{
    public string Module { get; init; } = string.Empty;

    public IReadOnlyList<PermissionResponse> Permissions { get; init; } = Array.Empty<PermissionResponse>();
}
