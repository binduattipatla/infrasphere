using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Sites;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;

namespace InfraSphere.Application.Services;

/// <summary>
/// The estate's sites: the access-control boundary every asset, work order and ticket
/// hangs off.
/// </summary>
/// <remarks>
/// There is no delete. A site with assets cannot be removed — the foreign keys refuse it —
/// and one without is simply deactivated, which keeps the code from being reused for a
/// different place while old reports still quote it.
/// </remarks>
public sealed class SiteService : ISiteService
{
    private readonly ISiteRepository _sites;
    private readonly ISiteScopeProvider _scope;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;

    public SiteService(
        ISiteRepository sites,
        ISiteScopeProvider scope,
        IUnitOfWork unitOfWork,
        IAuditLogger audit,
        ICurrentUser currentUser)
    {
        _sites = sites;
        _scope = scope;
        _unitOfWork = unitOfWork;
        _audit = audit;
        _currentUser = currentUser;
    }

    public async Task<Result<IReadOnlyList<SiteResponse>>> ListAsync(CancellationToken cancellationToken = default)
    {
        var sites = await _sites.ListAllAsync(cancellationToken);
        return Result<IReadOnlyList<SiteResponse>>.Success(sites.Select(ToResponse).ToList());
    }

    public async Task<Result<IReadOnlyList<SiteResponse>>> ListAccessibleAsync(CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        var sites = await _sites.ListActiveAsync(cancellationToken);

        return Result<IReadOnlyList<SiteResponse>>.Success(
            sites.Where(s => scope.Includes(s.Id)).Select(ToResponse).ToList());
    }

    public async Task<Result<SiteResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var site = await _sites.FindByIdAsync(id, cancellationToken);
        return site is null
            ? Result<SiteResponse>.NotFound(ErrorCodes.SiteNotFound, "That site does not exist.")
            : Result<SiteResponse>.Success(ToResponse(site));
    }

    public async Task<Result<SiteResponse>> CreateAsync(CreateSiteRequest request, CancellationToken cancellationToken = default)
    {
        var code = request.Code.Trim().ToUpperInvariant();

        if (await _sites.CodeExistsAsync(code, cancellationToken))
        {
            return Result<SiteResponse>.Conflict(ErrorCodes.SiteCodeAlreadyInUse, $"A site with code {code} already exists.");
        }

        if (!IsKnownTimezone(request.TimezoneId))
        {
            return InvalidTimezone<SiteResponse>();
        }

        var site = new Site { Id = Guid.NewGuid(), Code = code, IsActive = true };
        Apply(site, request);

        _sites.Add(site);

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.SiteCreated,
            UserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EntityType = nameof(Site),
            EntityId = site.Id.ToString(),
            Details = new Dictionary<string, object?> { ["code"] = site.Code }
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<SiteResponse>.Success(ToResponse(site));
    }

    public async Task<Result<SiteResponse>> UpdateAsync(Guid id, UpdateSiteRequest request, CancellationToken cancellationToken = default)
    {
        var site = await _sites.FindByIdAsync(id, cancellationToken);
        if (site is null)
        {
            return Result<SiteResponse>.NotFound(ErrorCodes.SiteNotFound, "That site does not exist.");
        }

        if (!IsKnownTimezone(request.TimezoneId))
        {
            return InvalidTimezone<SiteResponse>();
        }

        Apply(site, request);
        site.IsActive = request.IsActive;

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.SiteUpdated,
            UserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EntityType = nameof(Site),
            EntityId = site.Id.ToString()
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<SiteResponse>.Success(ToResponse(site));
    }

    private static void Apply(Site site, SiteFieldsRequest request)
    {
        site.Name = request.Name.Trim();
        site.AddressLine1 = Clean(request.AddressLine1);
        site.AddressLine2 = Clean(request.AddressLine2);
        site.City = Clean(request.City);
        site.State = Clean(request.State);
        site.PostalCode = Clean(request.PostalCode);
        site.Country = Clean(request.Country);
        site.TimezoneId = request.TimezoneId.Trim();
        site.GrossAreaSqFt = request.GrossAreaSqFt;
    }

    /// <summary>
    /// SLA clocks and maintenance windows run in site-local time, so an identifier the
    /// runtime cannot resolve would fail much later, somewhere much harder to diagnose.
    /// </summary>
    /// <remarks>
    /// On Linux — where the API is deployed — the runtime reads the IANA database
    /// directly, and the lookup is authoritative. On Windows it can only resolve an IANA
    /// identifier through ICU, which <c>InvariantGlobalization</c> switches off; there the
    /// check falls back to the identifier's shape, so local development is not blocked
    /// from creating "America/Phoenix".
    /// </remarks>
    private static bool IsKnownTimezone(string timezoneId)
    {
        var id = timezoneId.Trim();
        if (id.Equals("UTC", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out _))
        {
            return true;
        }

        return OperatingSystem.IsWindows() && IanaShape.IsMatch(id);
    }

    private static readonly System.Text.RegularExpressions.Regex IanaShape =
        new(@"^[A-Za-z]+(/[A-Za-z0-9_+\-]+){1,2}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static Result<T> InvalidTimezone<T>() =>
        Result<T>.Invalid(
            ErrorCodes.InvalidTimezone,
            "The time zone is not recognised.",
            new Dictionary<string, string[]>
            {
                ["timezoneId"] = new[] { "Use an IANA time zone identifier, such as America/Phoenix or Europe/London." }
            });

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    internal static SiteResponse ToResponse(Site site) => new()
    {
        Id = site.Id,
        Code = site.Code,
        Name = site.Name,
        AddressLine1 = site.AddressLine1,
        AddressLine2 = site.AddressLine2,
        City = site.City,
        State = site.State,
        PostalCode = site.PostalCode,
        Country = site.Country,
        TimezoneId = site.TimezoneId,
        GrossAreaSqFt = site.GrossAreaSqFt,
        IsActive = site.IsActive,
        CreatedAtUtc = site.CreatedAtUtc,
        UpdatedAtUtc = site.UpdatedAtUtc
    };
}
