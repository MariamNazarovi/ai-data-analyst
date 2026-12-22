namespace AIDataAnalyst.Domain.Exceptions;

/// <summary>
/// Raised when the language model provider is unreachable, rejects the request, times out, or
/// returns something that cannot be parsed into the expected structure.
/// </summary>
/// <remarks>
/// Callers that have a deterministic fallback catch this and degrade gracefully rather than
/// failing the whole request.
/// </remarks>
public sealed class AiServiceException : DomainException
{
    public AiServiceException(string message)
        : base(message)
    {
    }

    public AiServiceException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public override int StatusCode => 502;

    public override string ErrorCode => "ai_service_error";
}
