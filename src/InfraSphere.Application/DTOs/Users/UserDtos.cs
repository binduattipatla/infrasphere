using System.ComponentModel.DataAnnotations;
using InfraSphere.Application.Common;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Application.DTOs.Users;

/// <summary>Row shape for the user list. Kept narrow so the grid query stays cheap.</summary>
public sealed record UserSummaryResponse
{
    public Guid Id { get; init; }

    public string Email { get; init; } = string.Empty;

    public string FullName { get; init; } = string.Empty;

    public string? JobTitle { get; init; }

    public string? EmployeeNumber { get; init; }

    public string Status { get; init; } = string.Empty;

    public string? PrimarySiteName { get; init; }

    public DateTime? LastLoginAtUtc { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public IReadOnlyList<string> Roles { get; init; } = Array.Empty<string>();
}

/// <summary>Full user record, including effective permissions resolved across roles.</summary>
public sealed record UserDetailResponse
{
    public Guid Id { get; init; }

    public string Email { get; init; } = string.Empty;

    public bool EmailConfirmed { get; init; }

    public string FirstName { get; init; } = string.Empty;

    public string LastName { get; init; } = string.Empty;

    public string FullName { get; init; } = string.Empty;

    public string? PhoneNumber { get; init; }

    public string? JobTitle { get; init; }

    public string? EmployeeNumber { get; init; }

    public Guid? PrimarySiteId { get; init; }

    public string? PrimarySiteName { get; init; }

    public string Status { get; init; } = string.Empty;

    public DateTime? LastLoginAtUtc { get; init; }

    public DateTime? LockoutEndUtc { get; init; }

    public int AccessFailedCount { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime? UpdatedAtUtc { get; init; }

    public IReadOnlyList<string> Roles { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Permissions { get; init; } = Array.Empty<string>();

    public IReadOnlyList<SiteSummaryResponse> Sites { get; init; } = Array.Empty<SiteSummaryResponse>();
}

public sealed record SiteSummaryResponse
{
    public Guid Id { get; init; }

    public string Code { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;
}

/// <summary>Administrator-driven user creation. Distinct from self-registration: it may
/// set roles and site scope, and it never returns tokens.</summary>
public sealed record CreateUserRequest
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; init; } = string.Empty;

    /// <summary>
    /// Optional. When omitted the account is created without a usable password and the
    /// user must go through the forgot-password flow to set one, which keeps the
    /// administrator from ever knowing the user's credentials.
    /// </summary>
    [StringLength(128, MinimumLength = 12)]
    public string? Password { get; init; }

    [Required, StringLength(100, MinimumLength = 1)]
    public string FirstName { get; init; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 1)]
    public string LastName { get; init; } = string.Empty;

    [Phone, StringLength(32)]
    public string? PhoneNumber { get; init; }

    [StringLength(150)]
    public string? JobTitle { get; init; }

    [StringLength(64)]
    public string? EmployeeNumber { get; init; }

    public Guid? PrimarySiteId { get; init; }

    [StringItems(maxItems: 50, maxItemLength: 100)]
    public IReadOnlyList<string> Roles { get; init; } = Array.Empty<string>();

    [MaxLength(500)]
    public IReadOnlyList<Guid> SiteIds { get; init; } = Array.Empty<Guid>();
}

public sealed record UpdateUserRequest
{
    [Required, StringLength(100, MinimumLength = 1)]
    public string FirstName { get; init; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 1)]
    public string LastName { get; init; } = string.Empty;

    [Phone, StringLength(32)]
    public string? PhoneNumber { get; init; }

    [StringLength(150)]
    public string? JobTitle { get; init; }

    [StringLength(64)]
    public string? EmployeeNumber { get; init; }

    public Guid? PrimarySiteId { get; init; }

    [MaxLength(500)]
    public IReadOnlyList<Guid> SiteIds { get; init; } = Array.Empty<Guid>();
}

public sealed record UpdateUserStatusRequest
{
    // [Required] says nothing about a value type. This rejects a number that is not a
    // defined status, which the enum converter would otherwise let through.
    [EnumDataType(typeof(UserStatus))]
    public UserStatus Status { get; init; }

    [StringLength(400)]
    public string? Reason { get; init; }
}

public sealed record AssignRolesRequest
{
    /// <summary>
    /// The user's complete role set after the call — this replaces existing assignments
    /// rather than adding to them, so a client never has to diff.
    /// </summary>
    /// <remarks>
    /// No default on purpose. With one, a request that leaves the field out would bind to
    /// an empty list and silently strip every role the user holds; without one it binds
    /// to null and <c>[Required]</c> refuses it. Send <c>[]</c> to mean "no roles".
    /// </remarks>
    [Required, StringItems(maxItems: 50, maxItemLength: 100)]
    public IReadOnlyList<string> Roles { get; init; } = null!;
}

/// <summary>Filter, sort and page parameters for the user list.</summary>
public sealed record UserSearchQuery
{
    /// <summary>Free-text match against name, email and employee number.</summary>
    [StringLength(200)]
    public string? Search { get; init; }

    [EnumDataType(typeof(UserStatus))]
    public UserStatus? Status { get; init; }

    public Guid? SiteId { get; init; }

    [StringLength(100)]
    public string? Role { get; init; }

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 200)]
    public int PageSize { get; init; } = 25;

    /// <summary>One of: name, email, createdAt, lastLogin. Defaults to name.</summary>
    [OneOf("name", "email", "createdAt", "lastLogin")]
    public string? SortBy { get; init; }

    public bool SortDescending { get; init; }
}
