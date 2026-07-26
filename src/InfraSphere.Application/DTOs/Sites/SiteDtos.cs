using System.ComponentModel.DataAnnotations;

namespace InfraSphere.Application.DTOs.Sites;

public sealed record SiteResponse
{
    public Guid Id { get; init; }

    public string Code { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string? AddressLine1 { get; init; }

    public string? AddressLine2 { get; init; }

    public string? City { get; init; }

    public string? State { get; init; }

    public string? PostalCode { get; init; }

    public string? Country { get; init; }

    public string TimezoneId { get; init; } = "UTC";

    public decimal? GrossAreaSqFt { get; init; }

    public bool IsActive { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime? UpdatedAtUtc { get; init; }
}

/// <summary>The fields a site has besides its code, shared by create and update.</summary>
public abstract record SiteFieldsRequest
{
    [Required, StringLength(200, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [StringLength(200)]
    public string? AddressLine1 { get; init; }

    [StringLength(200)]
    public string? AddressLine2 { get; init; }

    [StringLength(100)]
    public string? City { get; init; }

    [StringLength(100)]
    public string? State { get; init; }

    [StringLength(20)]
    public string? PostalCode { get; init; }

    [StringLength(100)]
    public string? Country { get; init; }

    /// <summary>IANA identifier, e.g. "America/Phoenix". SLA clocks run in site-local time.</summary>
    [Required, StringLength(64, MinimumLength = 1)]
    public string TimezoneId { get; init; } = "UTC";

    [Range(typeof(decimal), "0", "999999999999")]
    public decimal? GrossAreaSqFt { get; init; }
}

public sealed record CreateSiteRequest : SiteFieldsRequest
{
    /// <summary>
    /// Short code, unique across the estate. Stored upper-case. Fixed once created: other
    /// systems and printed asset tags quote it.
    /// </summary>
    [Required, StringLength(32, MinimumLength = 1)]
    [RegularExpression("^[A-Za-z0-9][A-Za-z0-9_.-]*$", ErrorMessage = "Code may contain only letters, digits, '-', '_' and '.'.")]
    public string Code { get; init; } = string.Empty;
}

public sealed record UpdateSiteRequest : SiteFieldsRequest
{
    /// <summary>
    /// An inactive site keeps its assets and history but is not offered for new ones.
    /// </summary>
    public bool IsActive { get; init; } = true;
}
