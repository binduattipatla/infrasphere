namespace InfraSphere.Domain.Enums;

// Persisted as smallint, mirrored by CHECK constraints. Add members at the end; never
// renumber one.

public enum ServiceRequestStatus : short
{
    New = 0,
    Assigned = 1,
    InProgress = 2,

    /// <summary>Waiting on the person who raised it. The SLA clock is paused.</summary>
    AwaitingRequester = 3,

    /// <summary>Waiting on parts or a third party. The SLA clock is paused.</summary>
    AwaitingParts = 4,

    Resolved = 5,
    Closed = 6,
    Cancelled = 7
}

public enum ServiceRequestAction : short
{
    Assign = 0,
    Start = 1,
    AwaitRequester = 2,
    AwaitParts = 3,
    Resume = 4,
    Resolve = 5,
    Reopen = 6,
    Close = 7,
    Cancel = 8
}
