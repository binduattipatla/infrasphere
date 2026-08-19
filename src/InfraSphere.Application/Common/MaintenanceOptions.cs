namespace InfraSphere.Application.Common;

/// <summary>Maintenance settings, bound from the <c>Maintenance</c> configuration section.</summary>
public sealed class MaintenanceOptions
{
    public const string SectionName = "Maintenance";

    /// <summary>
    /// A draft whose estimated cost is above this must be approved before anyone is
    /// assigned. At or below it, assigning is the approval.
    /// </summary>
    public decimal ApprovalThreshold { get; set; } = 5000m;

    /// <summary>Whether the planned maintenance scheduler runs in this process.</summary>
    public bool SchedulerEnabled { get; set; } = true;

    /// <summary>How often the scheduler looks for plans that have fallen due.</summary>
    public TimeSpan SchedulerInterval { get; set; } = TimeSpan.FromHours(1);
}

/// <summary>
/// Site-local calendar arithmetic. A maintenance window of "02:00 Sunday" is site time, so
/// "is this plan due today" has to ask the site's calendar, not UTC's.
/// </summary>
public static class SiteClock
{
    public static TimeZoneInfo Resolve(string? timezoneId)
    {
        if (!string.IsNullOrWhiteSpace(timezoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(timezoneId, out var zone))
        {
            return zone;
        }

        // Unresolvable on this host (an IANA id on Windows under invariant globalization).
        // UTC is wrong by a few hours at worst, which for daily-granularity scheduling is
        // the difference of one run of the scheduler.
        return TimeZoneInfo.Utc;
    }

    public static DateOnly Today(string? timezoneId, DateTime utcNow) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), Resolve(timezoneId)));

    /// <summary>The UTC instant that is the start of <paramref name="date"/> at the site.</summary>
    public static DateTime StartOfDayUtc(string? timezoneId, DateOnly date)
    {
        var local = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(local, Resolve(timezoneId));
    }
}
