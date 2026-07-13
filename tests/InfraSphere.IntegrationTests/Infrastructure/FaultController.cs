using InfraSphere.Api.Authorization;
using InfraSphere.Domain.Common;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InfraSphere.IntegrationTests.Infrastructure;

/// <summary>
/// Endpoints that exist only in the test host, to provoke failures the real API is
/// written never to produce.
/// </summary>
/// <remarks>
/// The exception middleware cannot be tested through the real controllers precisely
/// because they do not throw. These do, on demand, so the tests can assert what a caller
/// sees when something genuinely goes wrong.
/// </remarks>
[ApiController]
[Route("api/v1/_faults")]
public sealed class FaultController : ControllerBase
{
    public const string SecretDetail = "secret-internal-detail";

    [HttpGet("unhandled")]
    [AllowAnonymous]
    public IActionResult Unhandled() =>
        throw new InvalidOperationException($"{SecretDetail}: Host=db.internal;Password=hunter2");

    [HttpGet("domain-rule")]
    [AllowAnonymous]
    public IActionResult DomainRule() =>
        throw new DomainException(Asset.AlreadyRetiredCode, "This asset has already been retired.");

    [HttpGet("timeout")]
    [AllowAnonymous]
    public IActionResult Timeout() => throw new TimeoutException($"{SecretDetail}: upstream did not answer");

    /// <summary>Two sites with one code: the second insert breaks a unique index.</summary>
    [HttpPost("unique-violation")]
    [AllowAnonymous]
    public async Task<IActionResult> UniqueViolation([FromServices] InfraSphereDbContext db)
    {
        var code = $"DUP-{Guid.NewGuid():N}"[..20];

        db.Sites.Add(new Site { Id = Guid.NewGuid(), Code = code, Name = "First" });
        db.Sites.Add(new Site { Id = Guid.NewGuid(), Code = code, Name = "Second" });
        await db.SaveChangesAsync();

        return NoContent();
    }

    [HttpGet("authenticated")]
    [Authorize]
    public IActionResult Authenticated() => Ok(new { ok = true });

    /// <summary>
    /// Guarded by a permission no real endpoint uses yet, which proves a policy is
    /// manufactured for a permission the moment an attribute names it.
    /// </summary>
    [HttpGet("needs-assets-retire")]
    [RequiresPermission(Permissions.Assets.Retire)]
    public IActionResult NeedsAssetsRetire() => Ok(new { ok = true });
}
