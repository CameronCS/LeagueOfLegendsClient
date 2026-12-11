using System.Diagnostics.CodeAnalysis;

namespace LeagueCompanion.Lcu;

public enum LcuErrorKind
{
    NotConnected,
    InvalidRequest,
    /// <summary>The client answered with a non-success status code.</summary>
    HttpError,
    Timeout,
    NetworkError,
    /// <summary>The client answered, but the body wasn't the shape we expected.</summary>
    InvalidResponse,
}

public sealed record LcuError(LcuErrorKind Kind, string Message, int? StatusCode = null)
{
    public override string ToString() =>
        StatusCode is { } status ? $"{Kind} ({status}): {Message}" : $"{Kind}: {Message}";
}

// Expected failures (client closed, endpoint changed, bad JSON) come back as values instead of
// exceptions, so every caller has to decide what a failure means for its feature.

public sealed class LcuResult
{
    private static readonly LcuResult SuccessInstance = new(null);

    private LcuResult(LcuError? error) => Error = error;

    public LcuError? Error { get; }

    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Error is null;

    public static LcuResult Success() => SuccessInstance;

    public static implicit operator LcuResult(LcuError error) => new(error);
}

public sealed class LcuResult<T>
{
    private LcuResult(T? value, LcuError? error)
    {
        Value = value;
        Error = error;
    }

    public T? Value { get; }

    public LcuError? Error { get; }

    [MemberNotNullWhen(true, nameof(Value))]
    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Error is null;

    public static LcuResult<T> Success(T value) => new(value, null);

    public static implicit operator LcuResult<T>(LcuError error) => new(default, error);
}
