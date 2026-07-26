namespace InfraSphere.Application.Common;

/// <summary>
/// The sites the current caller may act on.
/// </summary>
/// <remarks>
/// Permission says <em>what</em> a user may do; scope says <em>where</em>. The two are
/// checked independently: a technician holding <c>assets.update</c> may edit assets at
/// their own sites and nowhere else. A caller holding <c>platform.global_scope</c> gets
/// <see cref="Global"/> and is not filtered at all.
/// <para>
/// Everything that reads site-owned rows passes a scope to its repository, and the
/// repository turns it into one <c>WHERE site_id = ANY(...)</c> on an indexed column.
/// That is the "row-level scoping, built once" the module analysis calls for: vendors and
/// helpdesk reuse this type on their own site columns.
/// </para>
/// </remarks>
public sealed class SiteScope
{
    private readonly HashSet<Guid> _siteIds;

    private SiteScope(bool isGlobal, IEnumerable<Guid> siteIds)
    {
        IsGlobal = isGlobal;
        _siteIds = siteIds.ToHashSet();
    }

    /// <summary>Every site, present and future.</summary>
    public static SiteScope Global { get; } = new(true, Array.Empty<Guid>());

    /// <summary>No sites at all: an anonymous caller, or a user with no site assignments.</summary>
    public static SiteScope None { get; } = new(false, Array.Empty<Guid>());

    public static SiteScope For(IEnumerable<Guid> siteIds) => new(false, siteIds);

    public bool IsGlobal { get; }

    /// <summary>The permitted site ids. Empty and meaningless when <see cref="IsGlobal"/> is true.</summary>
    public IReadOnlyCollection<Guid> SiteIds => _siteIds;

    public bool Includes(Guid siteId) => IsGlobal || _siteIds.Contains(siteId);
}
