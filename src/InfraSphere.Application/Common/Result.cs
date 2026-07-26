namespace InfraSphere.Application.Common;

/// <summary>
/// How an operation ended. The API maps these onto HTTP status codes in one place
/// (<c>ApiControllerBase.ToActionResult</c>), so services never mention HTTP.
/// </summary>
public enum ResultStatus
{
    Success = 0,
    ValidationFailed = 1,
    NotFound = 2,
    Conflict = 3,
    Unauthorized = 4,
    Forbidden = 5
}

/// <summary>
/// Outcome of an application operation.
/// </summary>
/// <remarks>
/// Expected failures — a duplicate email, a bad password, an expired token — are values,
/// not exceptions. Exceptions are reserved for genuine faults, which keeps the happy
/// path readable and stops the API from having to catch its way through normal business
/// rules.
/// </remarks>
public class Result
{
    private static readonly IReadOnlyDictionary<string, string[]> NoErrors =
        new Dictionary<string, string[]>();

    protected Result(ResultStatus status, string? code, string? message, IReadOnlyDictionary<string, string[]>? errors)
    {
        Status = status;
        Code = code;
        Message = message;
        Errors = errors ?? NoErrors;
    }

    public ResultStatus Status { get; }

    public bool Succeeded => Status == ResultStatus.Success;

    /// <summary>Stable, machine-readable failure code — see <see cref="ErrorCodes"/>.</summary>
    public string? Code { get; }

    /// <summary>Human-readable message, safe to show a signed-in user.</summary>
    public string? Message { get; }

    /// <summary>Per-field validation messages, keyed by property name.</summary>
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    public static Result Success() => new(ResultStatus.Success, null, null, null);

    public static Result Invalid(string code, string message, IReadOnlyDictionary<string, string[]>? errors = null)
        => new(ResultStatus.ValidationFailed, code, message, errors);

    public static Result NotFound(string code, string message)
        => new(ResultStatus.NotFound, code, message, null);

    public static Result Conflict(string code, string message)
        => new(ResultStatus.Conflict, code, message, null);

    public static Result Unauthorized(string code, string message)
        => new(ResultStatus.Unauthorized, code, message, null);

    public static Result Forbidden(string code, string message)
        => new(ResultStatus.Forbidden, code, message, null);
}

/// <summary>A <see cref="Result"/> that carries a payload when it succeeds.</summary>
public sealed class Result<T> : Result
{
    private Result(T? value, ResultStatus status, string? code, string? message, IReadOnlyDictionary<string, string[]>? errors)
        : base(status, code, message, errors)
    {
        Value = value;
    }

    /// <summary>The payload. Non-null whenever <see cref="Result.Succeeded"/> is true.</summary>
    public T? Value { get; }

    public static Result<T> Success(T value) => new(value, ResultStatus.Success, null, null, null);

    /// <summary>
    /// Carries a failure across to a result of a different payload type, keeping its
    /// status, code, message and field errors — a not-found stays a not-found.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="failure"/> succeeded.</exception>
    public static Result<T> FailureFrom(Result failure)
    {
        if (failure.Succeeded)
        {
            throw new ArgumentException("Only a failed result can be carried across.", nameof(failure));
        }

        return new(default, failure.Status, failure.Code, failure.Message, failure.Errors);
    }

    public static new Result<T> Invalid(string code, string message, IReadOnlyDictionary<string, string[]>? errors = null)
        => new(default, ResultStatus.ValidationFailed, code, message, errors);

    public static new Result<T> NotFound(string code, string message)
        => new(default, ResultStatus.NotFound, code, message, null);

    public static new Result<T> Conflict(string code, string message)
        => new(default, ResultStatus.Conflict, code, message, null);

    public static new Result<T> Unauthorized(string code, string message)
        => new(default, ResultStatus.Unauthorized, code, message, null);

    public static new Result<T> Forbidden(string code, string message)
        => new(default, ResultStatus.Forbidden, code, message, null);
}
