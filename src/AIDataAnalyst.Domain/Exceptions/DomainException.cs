namespace AIDataAnalyst.Domain.Exceptions;

/// <summary>
/// Base class for every exception the application raises deliberately.
/// </summary>
/// <remarks>
/// The global exception handler maps these to a status code and shows <see cref="Exception.Message"/>
/// to the client. Anything that is <em>not</em> a <see cref="DomainException"/> is treated as an
/// unexpected fault: it is logged with its stack trace and reported to the client as a generic 500.
/// So only put text in these messages that is safe for a user to read.
/// </remarks>
public abstract class DomainException : Exception
{
    protected DomainException(string message)
        : base(message)
    {
    }

    protected DomainException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>HTTP status code this failure maps to.</summary>
    public abstract int StatusCode { get; }

    /// <summary>Stable machine-readable code, useful for the frontend and for log queries.</summary>
    public abstract string ErrorCode { get; }
}
