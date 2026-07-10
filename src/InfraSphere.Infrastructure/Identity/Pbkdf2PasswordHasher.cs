using System.Security.Cryptography;
using System.Text;
using InfraSphere.Application.Abstractions;

namespace InfraSphere.Infrastructure.Identity;

/// <summary>
/// PBKDF2-HMAC-SHA256 password hashing.
/// </summary>
/// <remarks>
/// The stored value is self-describing:
/// <code>PBKDF2$v1$&lt;iterations&gt;$&lt;base64 salt&gt;$&lt;base64 hash&gt;</code>
/// Because the parameters travel with the hash, <see cref="Iterations"/> can be raised at
/// any time: existing accounts keep verifying against the parameters they were created
/// with, and <see cref="Verify"/> reports <see cref="PasswordVerificationResult.SuccessRehashNeeded"/>
/// so the caller can upgrade the stored hash during the one moment it holds the plaintext.
/// <para>
/// PBKDF2 is used rather than Argon2id or bcrypt because it is in the base class library:
/// no extra dependency, no native binaries to ship, and it is what
/// ASP.NET Core Identity itself uses. If the estate later wants a memory-hard algorithm,
/// the version tag in the prefix is the seam to add it at.
/// </para>
/// </remarks>
public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const string Prefix = "PBKDF2";
    private const string Version = "v1";
    private const char Separator = '$';

    /// <summary>OWASP's floor for PBKDF2-HMAC-SHA256 at the time of writing.</summary>
    private const int Iterations = 210_000;

    private const int SaltSizeBytes = 16;
    private const int HashSizeBytes = 32;

    private static readonly HashAlgorithmName Algorithm = HashAlgorithmName.SHA256;

    public string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);

        var salt = RandomNumberGenerator.GetBytes(SaltSizeBytes);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            Iterations,
            Algorithm,
            HashSizeBytes);

        return string.Join(Separator, Prefix, Version, Iterations.ToString(), Convert.ToBase64String(salt), Convert.ToBase64String(hash));
    }

    public PasswordVerificationResult Verify(string hashedPassword, string providedPassword)
    {
        // A malformed or absent stored hash is a failed verification, never an exception.
        // Accounts created without a usable password rely on this.
        if (string.IsNullOrEmpty(hashedPassword) || string.IsNullOrEmpty(providedPassword))
        {
            return PasswordVerificationResult.Failed;
        }

        if (!TryParse(hashedPassword, out var iterations, out var salt, out var expectedHash))
        {
            return PasswordVerificationResult.Failed;
        }

        var actualHash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(providedPassword),
            salt,
            iterations,
            Algorithm,
            expectedHash.Length);

        // Constant-time comparison: a byte-by-byte compare that returns early would leak
        // how much of the hash matched.
        if (!CryptographicOperations.FixedTimeEquals(actualHash, expectedHash))
        {
            return PasswordVerificationResult.Failed;
        }

        return iterations < Iterations || expectedHash.Length != HashSizeBytes
            ? PasswordVerificationResult.SuccessRehashNeeded
            : PasswordVerificationResult.Success;
    }

    /// <summary>
    /// Burns a comparable amount of CPU when there is no account to verify against, so
    /// that an unknown email and a wrong password take indistinguishable time.
    /// </summary>
    public void SimulateVerification()
    {
        Span<byte> salt = stackalloc byte[SaltSizeBytes];
        RandomNumberGenerator.Fill(salt);

        var result = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes("simulated-verification"),
            salt,
            Iterations,
            Algorithm,
            HashSizeBytes);

        // Consume the result so the work cannot be optimised away.
        CryptographicOperations.ZeroMemory(result);
    }

    private static bool TryParse(string stored, out int iterations, out byte[] salt, out byte[] hash)
    {
        iterations = 0;
        salt = Array.Empty<byte>();
        hash = Array.Empty<byte>();

        var parts = stored.Split(Separator);
        if (parts.Length != 5 || parts[0] != Prefix || parts[1] != Version)
        {
            return false;
        }

        if (!int.TryParse(parts[2], out iterations) || iterations <= 0)
        {
            return false;
        }

        try
        {
            salt = Convert.FromBase64String(parts[3]);
            hash = Convert.FromBase64String(parts[4]);
        }
        catch (FormatException)
        {
            return false;
        }

        return salt.Length > 0 && hash.Length > 0;
    }
}
