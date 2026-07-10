using System.Collections;
using System.ComponentModel.DataAnnotations;

namespace InfraSphere.Application.Common;

/// <summary>
/// Restricts a string to a fixed set of values, ignoring case.
/// </summary>
/// <remarks>
/// For parameters like <c>sortBy</c>, where an unrecognised value used to fall back
/// silently to a default. A caller who mistypes a sort key should be told, not handed a
/// differently ordered page that looks plausible. Null and empty pass: pair with
/// <c>[Required]</c> when the value is mandatory.
/// </remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class OneOfAttribute : ValidationAttribute
{
    public OneOfAttribute(params string[] allowed)
    {
        Allowed = allowed;
    }

    public IReadOnlyList<string> Allowed { get; }

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is not string text || text.Length == 0)
        {
            return ValidationResult.Success;
        }

        if (Allowed.Contains(text.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            return ValidationResult.Success;
        }

        return new ValidationResult(
            $"{validationContext.DisplayName} must be one of: {string.Join(", ", Allowed)}.",
            validationContext.MemberName is null ? null : new[] { validationContext.MemberName });
    }
}

/// <summary>
/// Bounds a list of strings: how many items, how long each may be, and no blanks.
/// </summary>
/// <remarks>
/// <c>[StringLength]</c> does not look inside a collection, so without this a role or
/// permission list is unbounded — a single request could carry a million names, each a
/// megabyte long, and every one would reach a database query.
/// </remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class StringItemsAttribute : ValidationAttribute
{
    public StringItemsAttribute(int maxItems, int maxItemLength)
    {
        MaxItems = maxItems;
        MaxItemLength = maxItemLength;
    }

    public int MaxItems { get; }

    public int MaxItemLength { get; }

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is not IEnumerable items || value is string)
        {
            return ValidationResult.Success;
        }

        var count = 0;
        foreach (var item in items)
        {
            count++;

            if (count > MaxItems)
            {
                return Fail($"{validationContext.DisplayName} may contain at most {MaxItems} items.", validationContext);
            }

            if (item is not string text || string.IsNullOrWhiteSpace(text))
            {
                return Fail($"{validationContext.DisplayName} must not contain blank entries.", validationContext);
            }

            if (text.Length > MaxItemLength)
            {
                return Fail($"Each entry in {validationContext.DisplayName} must be {MaxItemLength} characters or fewer.", validationContext);
            }
        }

        return ValidationResult.Success;
    }

    private static ValidationResult Fail(string message, ValidationContext context) =>
        new(message, context.MemberName is null ? null : new[] { context.MemberName });
}
