namespace InfraSphere.Domain.Enums;

// Persisted as smallint, mirrored by CHECK constraints. Add members at the end; never
// renumber one.

/// <summary>Why the work exists.</summary>
public enum WorkOrderType : short
{
    /// <summary>Something broke and someone reported it.</summary>
    Reactive = 0,

    /// <summary>Raised by a maintenance plan on a schedule.</summary>
    Preventive = 1,

    /// <summary>Follow-up work found during another job or an inspection.</summary>
    Corrective = 2,

    Inspection = 3
}

public enum WorkOrderPriority : short
{
    Low = 0,
    Medium = 1,
    High = 2,

    /// <summary>Life safety or business stopped. Drop everything.</summary>
    Urgent = 3
}

/// <summary>
/// Where a work order is in its life. The allowed moves between these are the table in
/// <c>WorkOrder.Transitions</c>; nothing sets the status any other way.
/// </summary>
public enum WorkOrderStatus : short
{
    Draft = 0,
    Approved = 1,
    Assigned = 2,
    InProgress = 3,
    OnHold = 4,
    Completed = 5,
    Verified = 6,
    Closed = 7,
    Cancelled = 8
}

/// <summary>The things that can be done to a work order. Each maps to one permission.</summary>
public enum WorkOrderAction : short
{
    Approve = 0,
    Reject = 1,
    Assign = 2,
    Start = 3,
    Hold = 4,
    Resume = 5,
    Complete = 6,
    Verify = 7,
    Reopen = 8,
    Close = 9,
    Cancel = 10
}

/// <summary>One entry on a work order's log.</summary>
public enum WorkOrderLogType : short
{
    Note = 0,
    Labour = 1,
    Part = 2,

    /// <summary>Written by the state machine, never by hand.</summary>
    StatusChange = 3,

    Assignment = 4
}

public enum ApprovalDecision : short
{
    Approved = 0,
    Rejected = 1
}

/// <summary>The unit a maintenance plan repeats in.</summary>
public enum RecurrenceUnit : short
{
    Day = 0,
    Week = 1,
    Month = 2,
    Year = 3
}

public enum VendorStatus : short
{
    /// <summary>Being onboarded: not yet given work.</summary>
    Prospective = 0,

    Active = 1,

    /// <summary>Temporarily barred from new work, e.g. pending an investigation.</summary>
    Suspended = 2,

    /// <summary>No longer used. History and evaluations are kept.</summary>
    Inactive = 3
}

/// <summary>Computed from a contract's dates and termination, never stored.</summary>
public enum ContractStatus : short
{
    Upcoming = 0,
    Active = 1,
    Expired = 2,
    Terminated = 3
}
