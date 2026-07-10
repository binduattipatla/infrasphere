using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using Microsoft.IdentityModel.Tokens;

namespace InfraSphere.Infrastructure.Identity;

/// <summary>
/// Issues HMAC-SHA256 signed JWT access tokens.
/// </summary>
/// <remarks>
/// The token carries the user's roles and effective permissions as claims, so a request
/// can be authorized without touching the database. The cost of that is staleness: a
/// permission revoked now remains in an already-issued token until it expires. The
/// default 15-minute lifetime is the bound on that window, and anything that must take
/// effect immediately — deactivation, a password reset, a role change — rotates the
/// user's security stamp, which the API validates on every request.
/// </remarks>
public sealed class JwtAccessTokenService : IAccessTokenService
{
    private readonly JwtOptions _options;
    private readonly IDateTimeProvider _clock;
    private readonly SigningCredentials _signingCredentials;

    public JwtAccessTokenService(JwtOptions options, IDateTimeProvider clock)
    {
        _options = options;
        _clock = clock;

        var keyBytes = Encoding.UTF8.GetBytes(options.SigningKey);

        // HMAC-SHA256 needs at least 256 bits. Failing here, at construction, beats
        // discovering a weak key when the first token is rejected in production.
        if (keyBytes.Length < 32)
        {
            throw new InvalidOperationException(
                "Jwt:SigningKey must be at least 32 bytes (256 bits). Generate one with: openssl rand -base64 48");
        }

        _signingCredentials = new SigningCredentials(new SymmetricSecurityKey(keyBytes), SecurityAlgorithms.HmacSha256);
    }

    public AccessToken Create(AccessTokenDescriptor descriptor)
    {
        var now = _clock.UtcNow;
        var expiresAt = now.Add(_options.AccessTokenLifetime);
        var tokenId = Guid.NewGuid().ToString("N");

        var claims = new List<Claim>(8 + descriptor.Roles.Count + descriptor.Permissions.Count)
        {
            new(InfraSphereClaims.Subject, descriptor.UserId.ToString()),
            new(InfraSphereClaims.TokenId, tokenId),
            new(InfraSphereClaims.Email, descriptor.Email),
            new(InfraSphereClaims.Name, descriptor.FullName),
            new(InfraSphereClaims.SecurityStamp, descriptor.SecurityStamp.ToString())
        };

        if (descriptor.PrimarySiteId.HasValue)
        {
            claims.Add(new Claim(InfraSphereClaims.PrimarySite, descriptor.PrimarySiteId.Value.ToString()));
        }

        foreach (var role in descriptor.Roles)
        {
            claims.Add(new Claim(InfraSphereClaims.Role, role));
        }

        foreach (var permission in descriptor.Permissions)
        {
            claims.Add(new Claim(InfraSphereClaims.Permission, permission));
        }

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: now,
            expires: expiresAt,
            signingCredentials: _signingCredentials);

        var value = new JwtSecurityTokenHandler().WriteToken(token);

        return new AccessToken(value, expiresAt, tokenId);
    }
}

/// <summary>
/// Generates and hashes the opaque tokens used for refresh and password reset.
/// </summary>
/// <remarks>
/// 32 bytes from a cryptographic RNG, base64url-encoded so the value survives being put
/// in a URL query string unescaped. <see cref="Hash"/> is a plain SHA-256 with no salt,
/// deliberately: the input already has 256 bits of entropy, so there is nothing to brute
/// force, and an unsalted digest is deterministic and therefore indexable — which is what
/// lets a presented token be found in one lookup.
/// </remarks>
public sealed class SecureTokenGenerator : ISecureTokenGenerator
{
    private const int TokenSizeBytes = 32;

    public string CreateToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(TokenSizeBytes);
        return Base64UrlEncode(bytes);
    }

    public string Hash(string token)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);

        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToBase64String(digest);
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
