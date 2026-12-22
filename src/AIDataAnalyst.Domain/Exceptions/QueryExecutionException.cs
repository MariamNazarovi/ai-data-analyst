namespace AIDataAnalyst.Domain.Exceptions;

/// <summary>
/// Raised when a statement that passed the safety validator fails to execute — a misspelled column,
/// a type mismatch, a timeout.
/// </summary>
/// <remarks>
/// Distinct from a safety refusal, which is an expected outcome reported as a result rather than
/// thrown. A query naming a column that does not exist is a mistake, not an attack, and the user is
/// told what went wrong so they can fix it.
/// </remarks>
public sealed class QueryExecutionException : DomainException
{
    public QueryExecutionException(string message)
        : base(message)
    {
    }

    public QueryExecutionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public override int StatusCode => 422;

    public override string ErrorCode => "query_failed";
}
