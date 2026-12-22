namespace AIDataAnalyst.Domain.Exceptions;

/// <summary>Raised when a stored file cannot be parsed or profiled.</summary>
public sealed class DatasetProcessingException : DomainException
{
    public DatasetProcessingException(string message)
        : base(message)
    {
    }

    public DatasetProcessingException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public override int StatusCode => 422;

    public override string ErrorCode => "processing_failed";
}
