using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Domain.Constants;

namespace InfraSphere.Application.Services;

/// <summary>
/// Works out the current caller's <see cref="SiteScope"/> and remembers it for the rest of
/// the request.
/// </summary>
/// <remarks>
/// Site assignments are read from the database rather than from the access token. They
/// change without the user's security stamp rotating, and a scope that lagged by fifteen
/// minutes would let someone just moved off a site keep editing its assets. Registered
/// per request, so the one query is shared by every service the request touches.
/// </remarks>
public sealed class SiteScopeProvider : ISiteScopeProvider
{
    private readonly ICurrentUser _currentUser;
    private readonly ISiteRepository _sites;
    private SiteScope? _resolved;

    public SiteScopeProvider(ICurrentUser currentUser, ISiteRepository sites)
    {
        _currentUser = currentUser;
        _sites = sites;
    }

    public async Task<SiteScope> GetCurrentAsync(CancellationToken cancellationToken = default)
    {
        if (_resolved is not null)
        {
            return _resolved;
        }

        if (_currentUser.UserId is not { } userId)
        {
            return _resolved = SiteScope.None;
        }

        if (_currentUser.HasPermission(Permissions.Platform.GlobalScope))
        {
            return _resolved = SiteScope.Global;
        }

        var siteIds = await _sites.ListSiteIdsForUserAsync(userId, cancellationToken);
        return _resolved = SiteScope.For(siteIds);
    }
}
