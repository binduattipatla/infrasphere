using InfraSphere.Domain.Common;

namespace InfraSphere.Domain.Entities;

/// <summary>
/// A coarse-grained job function such as "Technician" or "Facility Manager".
/// </summary>
/// <remarks>
/// A role carries no authority of its own. Everything it can do is expressed as the
/// set of <see cref="Permission"/> rows granted to it, which is why no endpoint in
/// the API ever branches on a role name.
/// </remarks>
public class Role : AuditableEntity
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Upper-invariant form of <see cref="Name"/>, used for uniqueness and lookup.</summary>
    public string NormalizedName { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>
    /// Seeded roles the platform relies on. They can be re-permissioned but not renamed
    /// or deleted, so an administrator cannot lock everyone out by removing them.
    /// </summary>
    public bool IsSystemRole { get; set; }

    public ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();

    public ICollection<RolePermission> RolePermissions { get; set; } = new List<RolePermission>();
}
