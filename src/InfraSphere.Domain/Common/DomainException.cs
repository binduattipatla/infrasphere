namespace InfraSphere.Domain.Common;

/// <summary>
/// A business rule was broken by a call that should not have been made.
/// </summary>
/// <remarks>
/// Services report expected failures through <c>Result</c>. This is for the layer below
/// them: an entity refusing a transition it can never accept — retiring an asset that is
/// already disposed, say. A service is expected to check first and return a
/// <c>Result</c>; if it does not, the API turns this into a 409 carrying
/// <see cref="Code"/> rather than a 500, because the caller asked for something the
/// current state does not allow.
/// </remarks>
public class DomainException : Exception
{
    public DomainException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    /// <summary>Stable, machine-readable code, in the same namespace as the API's error codes.</summary>
    public string Code { get; }
}
