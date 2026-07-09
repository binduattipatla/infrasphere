using System;
using System.Collections.Generic;

namespace InfraSphere.Domain.Entities;

/// <summary>
/// A fine-grained, module-scoped capability named <c>&lt;module&gt;.&lt;action&gt;</c>,
/// for example <c>maintenance.approve</c>.
/// </summary>
/// <remarks>
/// This table is reference data owned by the application. It is reconciled from
/// <see cref="Constants.Permissions.All"/> on startup rather than edited by hand,
/// so the code and the database cannot drift apart.
/// </remarks>
public class Permission
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Owning IFM module, used to group the permission picker in the admin UI.</summary>
    public string Module { get; set; } = string.Empty;

    public string? Description { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public ICollection<RolePermission> RolePermissions { get; set; } = new List<RolePermission>();
}
