using InfraSphere.Domain.Common;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Domain.Entities;

/// <summary>
/// A place within a site: a building, a floor, a zone, a room.
/// </summary>
/// <remarks>
/// <see cref="Site"/> is the access-control boundary and stays the root; this is the tree
/// beneath it. Every location carries its <see cref="SiteId"/> directly, even when it has
/// a parent, so site scoping is one indexed column on every query rather than a walk up
/// the tree — and so the database can enforce that a child sits in the same site as its
/// parent.
/// </remarks>
public class Location : AuditableEntity
{
    public const char PathSeparator = '/';

    public Guid Id { get; set; }

    public Guid SiteId { get; set; }

    public Site Site { get; set; } = null!;

    public Guid? ParentLocationId { get; set; }

    public Location? Parent { get; set; }

    public LocationType Type { get; set; }

    /// <summary>Short identifier, unique within the site (e.g. "B1-02-214").</summary>
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>Codes from the top-level location down to this one, joined by '/'.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>Zero for a location directly beneath the site.</summary>
    public int Depth { get; set; }

    public decimal? GrossAreaSqFt { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<Location> Children { get; set; } = new List<Location>();

    public ICollection<Asset> Assets { get; set; } = new List<Asset>();

    public static string BuildPath(Location? parent, string code) =>
        parent is null ? code : $"{parent.Path}{PathSeparator}{code}";
}
