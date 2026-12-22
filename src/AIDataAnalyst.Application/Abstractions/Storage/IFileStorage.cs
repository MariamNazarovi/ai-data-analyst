namespace AIDataAnalyst.Application.Abstractions.Storage;

/// <summary>
/// Content-addressed-by-dataset file storage.
/// </summary>
/// <remarks>
/// Every method takes a dataset id and a bare file name; neither is ever concatenated with a
/// client-supplied path. Implementations must resolve the final path and verify it stays inside the
/// storage root, so a crafted file name cannot escape it. Swapping the local implementation for
/// blob storage is a registration change.
/// </remarks>
public interface IFileStorage
{
    /// <summary>Writes a file into the folder for a dataset and returns the name it was stored under.</summary>
    Task<string> SaveAsync(
        Guid datasetId,
        string fileName,
        Stream content,
        CancellationToken cancellationToken = default);

    Task<Stream> OpenReadAsync(Guid datasetId, string fileName, CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(Guid datasetId, string fileName, CancellationToken cancellationToken = default);

    Task<long> GetSizeAsync(Guid datasetId, string fileName, CancellationToken cancellationToken = default);

    /// <summary>Deletes everything belonging to a dataset, including the sandbox and any reports.</summary>
    Task DeleteDatasetAsync(Guid datasetId, CancellationToken cancellationToken = default);

    /// <summary>Absolute path of a stored file. Used by components that need a file path, such as SQLite.</summary>
    string GetAbsolutePath(Guid datasetId, string fileName);
}
