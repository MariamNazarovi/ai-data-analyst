namespace AIDataAnalyst.Application.Dtos.Common;

/// <summary>
/// The single response envelope used by every endpoint, so a client has exactly one shape to
/// handle for both success and failure.
/// </summary>
public class ApiResponse
{
    public bool Success { get; init; }

    public string Message { get; init; } = string.Empty;

    /// <summary>Flat list of human-readable problems. Empty on success.</summary>
    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();

    /// <summary>Per-field validation messages, keyed by field name. Null unless validation failed.</summary>
    public IReadOnlyDictionary<string, string[]>? ValidationErrors { get; init; }

    /// <summary>Stable machine-readable failure code, for client-side branching.</summary>
    public string? ErrorCode { get; init; }

    /// <summary>Correlates a client-visible failure with the server log entry for it.</summary>
    public string? TraceId { get; init; }

    public static ApiResponse Ok(string message = "Success") =>
        new() { Success = true, Message = message };

    public static ApiResponse Fail(string message, string? errorCode = null, params string[] errors) =>
        new() { Success = false, Message = message, ErrorCode = errorCode, Errors = errors };
}

/// <summary>An envelope carrying a payload.</summary>
public sealed class ApiResponse<T> : ApiResponse
{
    public T? Data { get; init; }

    public static ApiResponse<T> Ok(T data, string message = "Success") =>
        new() { Success = true, Message = message, Data = data };

    public static new ApiResponse<T> Fail(string message, string? errorCode = null, params string[] errors) =>
        new() { Success = false, Message = message, ErrorCode = errorCode, Errors = errors };
}
