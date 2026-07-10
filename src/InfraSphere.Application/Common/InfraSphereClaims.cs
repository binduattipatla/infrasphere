namespace InfraSphere.Application.Common;

/// <summary>
/// Claim types InfraSphere puts in its access tokens.
/// </summary>
/// <remarks>
/// Short, unqualified names rather than the long <c>schemas.xmlsoap.org/...</c> URIs that
/// .NET maps to by default. Tokens are smaller, and what is in them is legible when you
/// paste one into a decoder. The API turns the default inbound mapping off so these
/// arrive on the principal exactly as written here.
/// </remarks>
public static class InfraSphereClaims
{
    /// <summary>Subject — the user's id.</summary>
    public const string Subject = "sub";

    /// <summary>Token id, unique per issued access token.</summary>
    public const string TokenId = "jti";

    public const string Email = "email";

    public const string Name = "name";

    /// <summary>
    /// The user's security stamp at issue time. Rotating the stamp on the user record
    /// invalidates every token carrying the old value, which is how sign-out-everywhere
    /// and privilege changes take effect without a token blacklist.
    /// </summary>
    public const string SecurityStamp = "sst";

    /// <summary>The user's primary site, for scoping queries by default.</summary>
    public const string PrimarySite = "site";

    /// <summary>Role name. Repeated once per role.</summary>
    public const string Role = "role";

    /// <summary>
    /// Permission name. Repeated once per effective permission, so authorization is a
    /// claim lookup and needs no database round trip per request.
    /// </summary>
    public const string Permission = "perm";
}
