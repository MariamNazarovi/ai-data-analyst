namespace AIDataAnalyst.Domain.Exceptions;

/// <summary>
/// Raised when an upload is rejected before it is ever written to disk — wrong extension,
/// too large, empty, or content that does not match the declared format.
/// </summary>
public sealed class FileValidationException : DomainException
{
    public FileValidationException(string message)
        : base(message)
    {
    }

    public override int StatusCode => 400;

    public override string ErrorCode => "invalid_file";
}
