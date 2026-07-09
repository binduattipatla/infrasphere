namespace InfraSphere.Domain.Entities;

/// <summary>
/// Grants a user the right to act on a site beyond their primary one.
/// </summary>
/// <remarks>
/// Site scope and permission are independent checks: a permission says *what* a user
/// may do, this table says *where*. A user holding
/// <c>platform.global_scope</c> bypasses this table entirely.
/// </remarks>
public class UserSite
{
    public Guid UserId { get; set; }

    public User User { get; set; } = null!;

    public Guid SiteId { get; set; }

    public Site Site { get; set; } = null!;

    public DateTime AssignedAtUtc { get; set; }
}
