using System.Security.Claims;
using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Domain.Enums;
using InfraSphere.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace InfraSphere.Api.Authorization;

/// <summary>
/// Reads the caller's identity off the current request's principal.
/// </summary>
public sealed class CurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _accessor;

    public CurrentUser(IHttpContextAccessor accessor) => _accessor = accessor;

    private ClaimsPrincipal? Principal => _accessor.HttpContext?.User;

    public Guid? UserId =>
        Guid.TryParse(Principal?.FindFirstValue(InfraSphereClaims.Subject), out var id) ? id : null;

    public string? Email => Principal?.FindFirstValue(InfraSphereClaims.Email);

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public IReadOnlyCollection<string> Permissions =>
        Principal?.FindAll(InfraSphereClaims.Permission).Select(c => c.Value).ToArray() ?? Array.Empty<string>();

    public IReadOnlyCollection<string> Roles =>
        Principal?.FindAll(InfraSphereClaims.Role).Select(c => c.Value).ToArray() ?? Array.Empty<string>();

    public bool HasPermission(string permission) =>
        Principal?.HasClaim(InfraSphereClaims.Permission, permission) == true;
}

/// <summary>
/// Transport details of the current request, recorded on tokens and audit entries.
/// </summary>
public sealed class RequestContext : IRequestContext
{
    private readonly IHttpContextAccessor _accessor;

    public RequestContext(IHttpContextAccessor accessor) => _accessor = accessor;

    /// <summary>
    /// The remote address as ASP.NET Core sees it. Behind a proxy or load balancer that
    /// is the proxy's address unless forwarded headers are configured — see the note in
    /// <c>Program.cs</c>. Treat this as a diagnostic aid, never as an access-control input.
    /// </summary>
    public string? IpAddress => _accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public string? UserAgent => _accessor.HttpContext?.Request.Headers.UserAgent.ToString();
}

/// <summary>
/// Rejects an otherwise-valid access token whose security stamp no longer matches the
/// user's current one.
/// </summary>
/// <remarks>
/// This is what makes revocation work without a token blacklist. Deactivating an account,
/// resetting a password, changing someone's roles or signing out everywhere all rotate the
/// stamp; every token issued before that stops being accepted here.
/// <para>
/// The lookup is cached briefly (see <c>Auth:SecurityStampCacheDuration</c>) so a busy API is not
/// issuing one query per request. The cost is that a revocation can take up to that long
/// to bite — still far better than waiting out the access token's own lifetime, and the
/// window is a single constant to tune.
/// </para>
/// </remarks>
public static class SecurityStampValidator
{
    public static async Task ValidateAsync(TokenValidatedContext context)
    {
        var principal = context.Principal;
        if (principal is null)
        {
            context.Fail("No principal on the validated token.");
            return;
        }

        var userIdValue = principal.FindFirstValue(InfraSphereClaims.Subject);
        var stampValue = principal.FindFirstValue(InfraSphereClaims.SecurityStamp);

        if (!Guid.TryParse(userIdValue, out var userId) || !Guid.TryParse(stampValue, out var tokenStamp))
        {
            context.Fail("The token is missing its subject or security stamp.");
            return;
        }

        var services = context.HttpContext.RequestServices;
        var cache = services.GetRequiredService<IMemoryCache>();
        var cacheDuration = services.GetRequiredService<AuthOptions>().SecurityStampCacheDuration;
        var cacheKey = $"security-stamp:{userId}";

        if (cacheDuration <= TimeSpan.Zero || !cache.TryGetValue<Guid?>(cacheKey, out var currentStamp))
        {
            var db = services.GetRequiredService<InfraSphereDbContext>();

            currentStamp = await db.Users
                .AsNoTracking()
                .Where(u => u.Id == userId && u.Status == UserStatus.Active)
                .Select(u => (Guid?)u.SecurityStamp)
                .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

            if (cacheDuration > TimeSpan.Zero)
            {
                cache.Set(cacheKey, currentStamp, cacheDuration);
            }
        }

        // Null covers both "no such user" and "not active" — either way the token is dead.
        if (currentStamp is null || currentStamp.Value != tokenStamp)
        {
            context.Fail("The session is no longer valid. Sign in again.");
        }
    }
}
