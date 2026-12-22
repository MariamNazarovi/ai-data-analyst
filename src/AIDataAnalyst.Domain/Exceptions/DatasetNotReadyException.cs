using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Domain.Exceptions;

/// <summary>
/// Raised when an analytical endpoint is called for a dataset that has not finished processing.
/// Distinct from <see cref="NotFoundException"/> because the correct client behaviour is to retry.
/// </summary>
public sealed class DatasetNotReadyException : DomainException
{
    public DatasetNotReadyException(Guid datasetId, ProcessingStatus status)
        : base($"Dataset '{datasetId}' is not ready for analysis. Current status: {status}.")
    {
        Status = status;
    }

    public ProcessingStatus Status { get; }

    public override int StatusCode => 409;

    public override string ErrorCode => "dataset_not_ready";
}
