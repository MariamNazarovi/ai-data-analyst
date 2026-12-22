namespace AIDataAnalyst.Application.Common;

/// <summary>
/// Outcome of an operation that is expected to fail as part of normal flow — parsing model output,
/// for example — where throwing would be the wrong tool.
/// </summary>
public readonly struct Result<T>
{
    private Result(bool isSuccess, T? value, string? error)
    {
        IsSuccess = isSuccess;
        Value = value;
        Error = error;
    }

    public bool IsSuccess { get; }

    public bool IsFailure => !IsSuccess;

    public T? Value { get; }

    public string? Error { get; }

    public static Result<T> Success(T value) => new(true, value, null);

    public static Result<T> Failure(string error) => new(false, default, error);

    /// <summary>Returns the value on success, or <paramref name="fallback"/> on failure.</summary>
    public T? ValueOr(T? fallback) => IsSuccess ? Value : fallback;
}
