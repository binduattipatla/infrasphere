using FluentAssertions;
using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Infrastructure.Identity;
using Xunit;

namespace InfraSphere.UnitTests;

public sealed class PasswordHasherTests
{
    private const string Password = "Harbour-Kestrel-7!";

    private readonly Pbkdf2PasswordHasher _hasher = new();

    [Fact]
    public void The_stored_hash_reveals_nothing_about_the_password()
    {
        var hash = _hasher.Hash(Password);

        hash.Should().NotContain(Password);
        hash.Should().NotContain(Password.ToLowerInvariant());
    }

    [Fact]
    public void The_stored_hash_is_self_describing()
    {
        // Algorithm, format version, work factor, salt and digest all travel together, so
        // the work factor can be raised later without stranding existing accounts.
        var hash = _hasher.Hash(Password);

        var segments = hash.Split('$');
        segments.Should().HaveCount(5);
        segments[0].Should().Be("PBKDF2");
        segments[1].Should().Be("v1");
        int.Parse(segments[2]).Should().BeGreaterThanOrEqualTo(210_000, "OWASP's floor for PBKDF2-HMAC-SHA256");
    }

    [Fact]
    public void Every_hash_uses_a_fresh_salt()
    {
        // Without this, identical passwords produce identical hashes and one cracked
        // password reveals every account that shares it.
        _hasher.Hash(Password).Should().NotBe(_hasher.Hash(Password));
    }

    [Fact]
    public void The_correct_password_verifies()
    {
        var hash = _hasher.Hash(Password);

        _hasher.Verify(hash, Password).Should().Be(PasswordVerificationResult.Success);
    }

    [Theory]
    [InlineData("Harbour-Kestrel-7")]
    [InlineData("harbour-kestrel-7!")]
    [InlineData("Harbour-Kestrel-8!")]
    [InlineData("")]
    public void A_wrong_password_fails(string attempt)
    {
        var hash = _hasher.Hash(Password);

        _hasher.Verify(hash, attempt).Should().Be(PasswordVerificationResult.Failed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-hash")]
    [InlineData("PBKDF2$v2$210000$c2FsdA==$aGFzaA==")]
    [InlineData("PBKDF2$v1$notanumber$c2FsdA==$aGFzaA==")]
    [InlineData("PBKDF2$v1$210000$!!!not-base64!!!$aGFzaA==")]
    [InlineData("PBKDF2$v1$210000$c2FsdA==")]
    public void A_malformed_stored_hash_fails_rather_than_throwing(string stored)
    {
        // Accounts created by an administrator without a password, and any data corruption,
        // must produce a failed sign-in — never a 500.
        var verify = () => _hasher.Verify(stored, Password);

        verify.Should().NotThrow();
        verify().Should().Be(PasswordVerificationResult.Failed);
    }

    [Fact]
    public void A_hash_verifies_across_hasher_instances()
    {
        var hash = _hasher.Hash(Password);

        new Pbkdf2PasswordHasher().Verify(hash, Password).Should().Be(PasswordVerificationResult.Success);
    }

    [Fact]
    public void Simulating_a_verification_does_not_throw()
    {
        // Called on the sign-in path when no account matched, so it must be as boring as
        // it is slow.
        var simulate = () => _hasher.SimulateVerification();

        simulate.Should().NotThrow();
    }
}

public sealed class PasswordPolicyTests
{
    private readonly PasswordPolicy _policy = new();

    [Fact]
    public void A_strong_password_is_accepted()
    {
        _policy.IsAcceptable("Harbour-Kestrel-7!").Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_missing_password_is_rejected(string? password)
    {
        _policy.Validate(password).Should().ContainSingle().Which.Should().Contain("required");
    }

    [Fact]
    public void Every_broken_rule_is_reported_at_once()
    {
        var failures = _policy.Validate("abc");

        failures.Should().HaveCountGreaterThan(3);
    }

    [Fact]
    public void A_password_containing_the_local_part_of_the_email_is_rejected()
    {
        _policy.Validate("Brightwater-99!", "brightwater@infrasphere.io")
            .Should().Contain(f => f.Contains("email address"));
    }

    [Fact]
    public void A_short_email_local_part_does_not_trigger_the_email_rule()
    {
        // A two-letter local part would otherwise reject almost any password containing
        // those letters in sequence.
        _policy.Validate("Harbour-Kestrel-7!", "jo@infrasphere.io")
            .Should().NotContain(f => f.Contains("email address"));
    }

    [Fact]
    public void Common_words_are_rejected_even_when_dressed_up()
    {
        _policy.IsAcceptable("MyPassword123!").Should().BeFalse();
        _policy.IsAcceptable("Welcome1-Welcome1!").Should().BeFalse();
    }

    [Fact]
    public void An_overly_long_password_is_rejected()
    {
        // An unbounded password is a denial-of-service vector: PBKDF2 cost scales with
        // input length.
        var enormous = new string('A', 200) + "a1!";

        _policy.Validate(enormous).Should().Contain(f => f.Contains("no more than"));
    }

    [Fact]
    public void The_policy_can_be_relaxed_through_configuration()
    {
        var relaxed = new PasswordPolicy
        {
            MinimumLength = 8,
            RequireNonAlphanumeric = false,
            RequireDigit = false
        };

        relaxed.IsAcceptable("Harbourly").Should().BeTrue();
    }
}
