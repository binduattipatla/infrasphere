namespace InfraSphere.Domain.Enums;

// Persisted as smallint, mirrored by CHECK constraints. Add members at the end; never
// renumber one.

public enum AttestationOutcome : short
{
    Pass = 0,

    /// <summary>Passed, with findings to address. Counts as compliant.</summary>
    PassWithObservations = 1,

    Fail = 2
}

/// <summary>Computed from an obligation's due date and last outcome, never stored.</summary>
public enum ComplianceStatus : short
{
    Compliant = 0,
    DueSoon = 1,
    Overdue = 2,
    NonCompliant = 3,
    Inactive = 4
}

public enum WorkspaceType : short
{
    Desk = 0,
    Office = 1,
    MeetingRoom = 2,
    Collaboration = 3,
    Other = 4
}

public enum OccupancySource : short
{
    Manual = 0,
    Sensor = 1,
    Badge = 2
}
