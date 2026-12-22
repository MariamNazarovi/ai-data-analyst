namespace AIDataAnalyst.Application.Abstractions.Services;

/// <summary>
/// The pipeline that turns a stored file into a profiled, queryable dataset: parse, infer types,
/// profile, materialise the sandbox, persist.
/// </summary>
/// <remarks>
/// Runs on the background worker. It owns the dataset's status transitions and is responsible for
/// recording a useful error message on failure rather than leaving a dataset stuck in
/// <c>Processing</c>.
/// </remarks>
public interface IDatasetProcessingService
{
    Task ProcessAsync(Guid datasetId, CancellationToken cancellationToken = default);
}
