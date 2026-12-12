namespace InWiki.Application.Messaging;

/// <summary>Why a command or query failed. The API turns each kind into an HTTP status.</summary>
public enum ErrorKind
{
    /// <summary>The input breaks a rule, like a short password (400).</summary>
    Validation,

    /// <summary>Wrong email, password or setup code (401).</summary>
    Unauthorized,

    /// <summary>The thing doesn't exist (404).</summary>
    NotFound,

    /// <summary>It can't be done in the current state, like a duplicate email (409).</summary>
    Conflict
}

/// <summary>A failure with a message that is safe to show to the user.</summary>
public sealed record Error(ErrorKind Kind, string Message)
{
    public static Error Validation(string message) => new(ErrorKind.Validation, message);
    public static Error Unauthorized(string message) => new(ErrorKind.Unauthorized, message);
    public static Error NotFound(string message) => new(ErrorKind.NotFound, message);
    public static Error Conflict(string message) => new(ErrorKind.Conflict, message);
}

/// <summary>Lets generic code, like <see cref="ValidationBehavior{TRequest, TResponse}"/>, create a failed result.</summary>
public interface IFailure<TSelf> where TSelf : IFailure<TSelf>
{
    static abstract TSelf Failure(Error error);
}

/// <summary>
/// The outcome of a command that returns no value. Expected failures (bad input, not found) are
/// returned instead of thrown, so callers must handle them and exceptions stay for real faults.
/// </summary>
public class Result : IFailure<Result>
{
    protected Result(Error? error) => Error = error;

    public Error? Error { get; }
    public bool IsSuccess => Error is null;

    public static Result Success() => new(null);
    public static Result Failure(Error error) => new(error);

    public static implicit operator Result(Error error) => new(error);
}

/// <summary>The outcome of a command or query that returns a value when it succeeds.</summary>
public sealed class Result<T> : Result, IFailure<Result<T>>
{
    private readonly T? value;

    private Result(T value) : base(null) => this.value = value;
    private Result(Error error) : base(error) { }

    /// <summary>The value. Only read it after checking <see cref="Result.IsSuccess"/>.</summary>
    public T Value => IsSuccess ? value! : throw new InvalidOperationException("A failed result has no value.");

    public static new Result<T> Failure(Error error) => new(error);

    public static implicit operator Result<T>(T value) => new(value);
    public static implicit operator Result<T>(Error error) => new(error);
}
