namespace InfraSphere.Domain.Enums;

// Every enum in this file is persisted as a smallint. The numeric values are part of the
// database contract and are mirrored by CHECK constraints: add new members at the end,
// and never renumber an existing one.

/// <summary>Where an asset is in its life.</summary>
public enum AssetStatus : short
{
    /// <summary>On order or delivered but not yet commissioned.</summary>
    Planned = 0,

    InService = 1,

    /// <summary>Temporarily unavailable because work is being carried out on it.</summary>
    UnderMaintenance = 2,

    /// <summary>Failed or isolated, with no work in progress.</summary>
    OutOfService = 3,

    /// <summary>No longer in use but still on the estate. History is retained.</summary>
    Retired = 4,

    /// <summary>Physically gone: sold, scrapped or returned. Terminal.</summary>
    Disposed = 5
}

/// <summary>
/// How much it matters when the asset fails. Drives helpdesk SLA targets and planned
/// maintenance frequency, which is why it is a structured field rather than a tag.
/// </summary>
public enum AssetCriticality : short
{
    Low = 0,
    Medium = 1,
    High = 2,

    /// <summary>Life safety or business continuity: fire systems, generators, lifts.</summary>
    Critical = 3
}

/// <summary>The level of a node in the location tree beneath a site.</summary>
public enum LocationType : short
{
    Building = 0,
    Floor = 1,
    Zone = 2,
    Room = 3,

    /// <summary>Outside any building: car parks, compounds, roof plant areas.</summary>
    External = 4
}

/// <summary>What happened to an asset. One row in <c>asset_lifecycle_events</c> per occurrence.</summary>
public enum AssetLifecycleEventType : short
{
    Registered = 0,
    Commissioned = 1,

    /// <summary>Moved to another location within the same site.</summary>
    Relocated = 2,

    /// <summary>Moved to another site. An access-control event: it changes who can see the asset.</summary>
    Transferred = 3,

    StatusChanged = 4,
    Serviced = 5,
    Retired = 6,
    Disposed = 7,

    /// <summary>A change to the master record itself: reclassified, re-tagged, re-parented.</summary>
    Updated = 8
}

public enum AssetDocumentType : short
{
    Manual = 0,
    Warranty = 1,
    Certificate = 2,
    Drawing = 3,
    Photograph = 4,
    Other = 5
}

/// <summary>How a meter's readings relate to one another.</summary>
public enum MeterType : short
{
    /// <summary>Only ever goes up: run hours, odometer, energy consumed. Usage is the difference between readings.</summary>
    Cumulative = 0,

    /// <summary>A point-in-time value that moves both ways: temperature, pressure, vibration.</summary>
    Gauge = 1
}

public enum MeterReadingSource : short
{
    Manual = 0,
    Imported = 1,
    Sensor = 2
}
