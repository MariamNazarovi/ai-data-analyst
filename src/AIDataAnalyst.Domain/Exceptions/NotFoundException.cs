namespace AIDataAnalyst.Domain.Exceptions;

/// <summary>Raised when a requested aggregate does not exist.</summary>
public sealed class NotFoundException : DomainException
{
    public NotFoundException(string message)
        : base(message)
    {
    }

    public NotFoundException(string entityName, object key)
        : base($"{entityName} '{key}' was not found.")
    {
    }

    public override int StatusCode => 404;

    public override string ErrorCode => "not_found";
}
