using InfraSphere.Domain.Common;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Domain.Entities;

/// <summary>
/// Somewhere people work: a desk, an office, a meeting room. Lives in a
/// <see cref="Location"/> — the room or floor from the Assets module — and carries its
/// site directly, like everything else that is site-scoped.
/// </summary>
public class Workspace : AuditableEntity
{
    public Guid Id { get; set; }

    public Guid SiteId { get; set; }

    public Site Site { get; set; } = null!;

    public Guid LocationId { get; set; }

    public Location Location { get; set; } = null!;

    /// <summary>Unique within the site, e.g. "B1-02-D014".</summary>
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public WorkspaceType Type { get; set; }

    /// <summary>How many people it seats.</summary>
    public int Capacity { get; set; } = 1;

    public bool IsActive { get; set; } = true;

    public ICollection<SpaceAllocation> Allocations { get; set; } = new List<SpaceAllocation>();
}

/// <summary>
/// A workspace given to a person or a team for a period. An open-ended allocation has no
/// <see cref="EndsOn"/>. Ending one keeps the row: who sat where, and when, is history.
/// </summary>
public class SpaceAllocation
{
    public Guid Id { get; set; }

    public Guid WorkspaceId { get; set; }

    public Workspace Workspace { get; set; } = null!;

    /// <summary>The person, when allocated to one.</summary>
    public Guid? UserId { get; set; }

    public User? User { get; set; }

    /// <summary>The team or department, when allocated to a group rather than a person.</summary>
    public string? Team { get; set; }

    public DateOnly StartsOn { get; set; }

    public DateOnly? EndsOn { get; set; }

    public string? Notes { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public bool IsCurrentOn(DateOnly date) => StartsOn <= date && (EndsOn is null || EndsOn >= date);

    public bool Overlaps(DateOnly start, DateOnly? end) =>
        StartsOn <= (end ?? DateOnly.MaxValue) && (EndsOn ?? DateOnly.MaxValue) >= start;
}

/// <summary>
/// How many people were in a location at a moment — counted by hand, by a sensor or from
/// badge data. Utilisation is these against the capacity of the workspaces there.
/// </summary>
public class OccupancyReading
{
    public long Id { get; set; }

    public Guid SiteId { get; set; }

    public Guid LocationId { get; set; }

    public Location Location { get; set; } = null!;

    public DateTime ObservedAtUtc { get; set; }

    public int Occupants { get; set; }

    public OccupancySource Source { get; set; }

    public Guid? RecordedByUserId { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
