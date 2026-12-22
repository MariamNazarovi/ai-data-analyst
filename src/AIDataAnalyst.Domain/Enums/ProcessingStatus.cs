namespace AIDataAnalyst.Domain.Enums;

/// <summary>Lifecycle of a dataset from upload to a queryable, profiled state.</summary>
public enum ProcessingStatus
{
    /// <summary>Stored on disk, waiting to be picked up by the background processor.</summary>
    Pending = 0,

    /// <summary>Currently being parsed, materialised and profiled.</summary>
    Processing = 1,

    /// <summary>Successfully profiled; all analytical endpoints are available.</summary>
    Completed = 2,

    /// <summary>Processing failed; <see cref="Entities.Dataset.ErrorMessage"/> explains why.</summary>
    Failed = 3
}
