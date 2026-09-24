using System.ComponentModel.DataAnnotations;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Application.DTOs.Space;

public sealed record WorkspaceResponse
{
    public Guid Id { get; init; }

    public Guid SiteId { get; init; }

    public string SiteCode { get; init; } = string.Empty;

    public Guid LocationId { get; init; }

    public string LocationPath { get; init; } = string.Empty;

    public string Code { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public WorkspaceType Type { get; init; }

    public int Capacity { get; init; }

    public bool IsActive { get; init; }

    /// <summary>Allocations in force today. A desk has at most one; an office as many as it seats.</summary>
    public IReadOnlyList<AllocationResponse> CurrentAllocations { get; init; } = Array.Empty<AllocationResponse>();
}

public sealed record AllocationResponse
{
    public Guid Id { get; init; }

    public Guid WorkspaceId { get; init; }

    public Guid? UserId { get; init; }

    public string? UserName { get; init; }

    public string? Team { get; init; }

    public DateOnly StartsOn { get; init; }

    public DateOnly? EndsOn { get; init; }

    public string? Notes { get; init; }
}

public abstract record WorkspaceFieldsRequest
{
    public Guid LocationId { get; init; }

    [Required, StringLength(200, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [EnumDataType(typeof(WorkspaceType))]
    public WorkspaceType Type { get; init; } = WorkspaceType.Desk;

    [Range(1, 10000)]
    public int Capacity { get; init; } = 1;
}

public sealed record CreateWorkspaceRequest : WorkspaceFieldsRequest
{
    public Guid SiteId { get; init; }

    [Required, StringLength(64, MinimumLength = 1)]
    [RegularExpression("^[A-Za-z0-9][A-Za-z0-9_.-]*$", ErrorMessage = "Code may contain only letters, digits, '-', '_' and '.'.")]
    public string Code { get; init; } = string.Empty;
}

public sealed record UpdateWorkspaceRequest : WorkspaceFieldsRequest
{
    public bool IsActive { get; init; } = true;
}

public sealed record AllocateWorkspaceRequest
{
    /// <summary>The person. Or <see cref="Team"/>, or both.</summary>
    public Guid? UserId { get; init; }

    [StringLength(150)]
    public string? Team { get; init; }

    public DateOnly StartsOn { get; init; }

    /// <summary>Null for an open-ended allocation.</summary>
    public DateOnly? EndsOn { get; init; }

    [StringLength(400)]
    public string? Notes { get; init; }
}

public sealed record EndAllocationRequest
{
    /// <summary>The last day of the allocation. Defaults to today.</summary>
    public DateOnly? EndsOn { get; init; }
}

public sealed record RecordOccupancyRequest
{
    public Guid LocationId { get; init; }

    public DateTime ObservedAtUtc { get; init; }

    [Range(0, 100000)]
    public int Occupants { get; init; }

    [EnumDataType(typeof(OccupancySource))]
    public OccupancySource Source { get; init; } = OccupancySource.Manual;
}

public sealed record LocationUtilisationResponse
{
    public Guid LocationId { get; init; }

    public string LocationPath { get; init; } = string.Empty;

    public string LocationName { get; init; } = string.Empty;

    /// <summary>Active workspaces here and beneath.</summary>
    public int Workspaces { get; init; }

    /// <summary>Seats in those workspaces.</summary>
    public int Capacity { get; init; }

    /// <summary>Workspaces with a current allocation.</summary>
    public int AllocatedWorkspaces { get; init; }

    public int Readings { get; init; }

    public decimal? AverageOccupants { get; init; }

    public int? PeakOccupants { get; init; }

    /// <summary>Average occupants against capacity. Null with no readings or no capacity.</summary>
    public decimal? AverageUtilisationPercent { get; init; }

    public decimal? PeakUtilisationPercent { get; init; }
}

public sealed record UtilisationResponse
{
    public Guid SiteId { get; init; }

    public DateOnly From { get; init; }

    public DateOnly To { get; init; }

    public int Capacity { get; init; }

    public int Workspaces { get; init; }

    public int AllocatedWorkspaces { get; init; }

    public decimal? AllocationPercent => Workspaces == 0 ? null : Math.Round(100m * AllocatedWorkspaces / Workspaces, 1);

    public IReadOnlyList<LocationUtilisationResponse> Locations { get; init; } = Array.Empty<LocationUtilisationResponse>();
}
