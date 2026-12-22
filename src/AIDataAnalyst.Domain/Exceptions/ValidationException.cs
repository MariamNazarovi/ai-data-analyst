namespace AIDataAnalyst.Domain.Exceptions;

/// <summary>
/// Raised when client input fails validation. Carries per-field messages so the UI can attach
/// them to the right input.
/// </summary>
public sealed class ValidationException : DomainException
{
    public ValidationException(string message)
        : base(message)
    {
        Errors = new Dictionary<string, string[]>();
    }

    public ValidationException(string message, IDictionary<string, string[]> errors)
        : base(message)
    {
        Errors = errors;
    }

    public IDictionary<string, string[]> Errors { get; }

    public override int StatusCode => 400;

    public override string ErrorCode => "validation_failed";
}
