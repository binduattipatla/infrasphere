using InfraSphere.Application.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace InfraSphere.Api.Authorization;

/// <summary>
/// Requires the caller to hold one named permission.
/// </summary>
public sealed class PermissionRequirement : IAuthorizationRequirement
{
    public PermissionRequirement(string permission) => Permission = permission;

    public string Permission { get; }
}

/// <summary>
/// Satisfies a <see cref="PermissionRequirement"/> from the <c>perm</c> claims in the
/// access token.
/// </summary>
/// <remarks>
/// No database round trip: the token already carries the user's effective permissions.
/// What keeps that safe is that the token is signed, short-lived, and validated against
/// the user's current security stamp on every request — see
/// <c>SecurityStampValidator</c> — so a token whose permissions have since been revoked
/// stops being accepted.
/// </remarks>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.User.HasClaim(InfraSphereClaims.Permission, requirement.Permission))
        {
            context.Succeed(requirement);
        }

        // Deliberately no Fail() call: another handler may satisfy this requirement, and
        // failing here would veto that.
        return Task.CompletedTask;
    }
}

/// <summary>
/// Manufactures an authorization policy for any permission name on demand.
/// </summary>
/// <remarks>
/// The alternative is registering ~40 policies by hand in <c>Program.cs</c> and adding one
/// every time a permission is introduced — a step that is easy to forget and fails
/// closed only if you are lucky. Here, <c>[RequiresPermission("assets.read")]</c> works
/// the moment it is written. Policies are cached by name after first use.
/// </remarks>
public sealed class PermissionPolicyProvider : IAuthorizationPolicyProvider
{
    private readonly DefaultAuthorizationPolicyProvider _fallback;

    public PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
    {
        // Anything not matching the permission prefix — a hand-written policy, the default
        // policy — falls through to the built-in provider.
        _fallback = new DefaultAuthorizationPolicyProvider(options);
    }

    public Task<AuthorizationPolicy> GetDefaultPolicyAsync() => _fallback.GetDefaultPolicyAsync();

    public Task<AuthorizationPolicy?> GetFallbackPolicyAsync() => _fallback.GetFallbackPolicyAsync();

    public Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (!policyName.StartsWith(RequiresPermissionAttribute.PolicyPrefix, StringComparison.Ordinal))
        {
            return _fallback.GetPolicyAsync(policyName);
        }

        var permission = policyName[RequiresPermissionAttribute.PolicyPrefix.Length..];

        var policy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new PermissionRequirement(permission))
            .Build();

        return Task.FromResult<AuthorizationPolicy?>(policy);
    }
}

/// <summary>
/// Requires the named permission on an action or controller:
/// <c>[RequiresPermission(Permissions.Assets.Read)]</c>.
/// </summary>
/// <remarks>
/// Always name a permission, never a role. Roles are configuration an administrator can
/// change at runtime; permissions are the contract the code is written against. An
/// endpoint that checks for "Facility Manager" breaks the moment someone creates a
/// "Regional Facility Manager" who should also have been allowed in.
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
public sealed class RequiresPermissionAttribute : AuthorizeAttribute
{
    public const string PolicyPrefix = "perm:";

    public RequiresPermissionAttribute(string permission)
    {
        Permission = permission;
        Policy = PolicyPrefix + permission;
    }

    public string Permission { get; }
}
