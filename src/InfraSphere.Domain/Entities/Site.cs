using InfraSphere.Domain.Common;

namespace InfraSphere.Domain.Entities;

/// <summary>
/// A physical location under management: a building, campus, plant or floor.
/// Assets, work orders, contracts and tickets all hang off a site, which makes
/// it the primary access-control boundary alongside role.
/// </summary>
public class Site : AuditableEntity
{
    public Guid Id { get; set; }

    /// <summary>Short human-facing code, unique across the estate (e.g. "PHX-01").</summary>
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? AddressLine1 { get; set; }

    public string? AddressLine2 { get; set; }

    public string? City { get; set; }

    public string? State { get; set; }

    public string? PostalCode { get; set; }

    public string? Country { get; set; }

    /// <summary>
    /// IANA time zone identifier (e.g. "America/Phoenix"). Maintenance windows and
    /// SLA clocks are evaluated in site-local time, so this is required.
    /// </summary>
    public string TimezoneId { get; set; } = "UTC";

    public decimal? GrossAreaSqFt { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<User> PrimaryUsers { get; set; } = new List<User>();

    public ICollection<UserSite> UserSites { get; set; } = new List<UserSite>();
}
