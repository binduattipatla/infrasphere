namespace InfraSphere.Domain.Entities;

/// <summary>
/// Assignment of a <see cref="Role"/> to a <see cref="User"/>.
/// Modelled as an explicit entity rather than a skip navigation so the assignment
/// itself can be audited — who granted it and when.
/// </summary>
public class UserRole
{
    public Guid UserId { get; set; }

    public User User { get; set; } = null!;

    public Guid RoleId { get; set; }

    public Role Role { get; set; } = null!;

    public DateTime AssignedAtUtc { get; set; }

    /// <summary>The administrator who made the assignment. Null for seeded assignments.</summary>
    public Guid? AssignedByUserId { get; set; }

    public User? AssignedByUser { get; set; }
}
