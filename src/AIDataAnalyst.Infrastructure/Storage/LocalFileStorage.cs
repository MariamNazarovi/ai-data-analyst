using AIDataAnalyst.Application.Abstractions.Storage;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Domain.Exceptions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Infrastructure.Storage;

/// <summary>
/// Stores dataset files on the local filesystem, one folder per dataset.
/// </summary>
/// <remarks>
/// <para>
/// Every path is built from a GUID folder and a bare file name, then verified to resolve inside the
/// storage root before it is used. That check is not redundant with the file-name sanitiser: they
/// guard different things. The sanitiser decides what a name may contain; this decides where a path
/// may point. Path traversal bugs come from trusting one of those to cover the other.
/// </para>
/// <para>
/// Local disk suits a single-node deployment. Moving to blob storage means writing another
/// <see cref="IFileStorage"/> and changing one registration — nothing above this layer knows a
/// filesystem is involved, except that <see cref="GetAbsolutePath"/> exists for SQLite, which needs
/// a real path.
/// </para>
/// </remarks>
public sealed class LocalFileStorage : IFileStorage
{
    private readonly string _rootPath;
    private readonly ILogger<LocalFileStorage> _logger;

    public LocalFileStorage(
        IOptions<FileUploadOptions> options,
        IHostEnvironment environment,
        ILogger<LocalFileStorage> logger)
    {
        _logger = logger;

        var configured = options.Value.StorageRootPath;

        _rootPath = Path.IsPathRooted(configured)
            ? Path.GetFullPath(configured)
            : Path.GetFullPath(Path.Combine(environment.ContentRootPath, configured));

        Directory.CreateDirectory(_rootPath);
    }

    public async Task<string> SaveAsync(
        Guid datasetId,
        string fileName,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        var directory = GetDatasetDirectory(datasetId);
        Directory.CreateDirectory(directory);

        var safeName = Path.GetFileName(fileName);
        var path = ResolveWithinRoot(directory, safeName);

        await using (var file = new FileStream(
                         path,
                         FileMode.Create,
                         FileAccess.Write,
                         FileShare.None,
                         bufferSize: 81_920,
                         useAsync: true))
        {
            await content.CopyToAsync(file, cancellationToken);
        }

        _logger.LogDebug("Stored file {FileName} for dataset {DatasetId}.", safeName, datasetId);

        return safeName;
    }

    public Task<Stream> OpenReadAsync(
        Guid datasetId,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        var path = ResolveWithinRoot(GetDatasetDirectory(datasetId), Path.GetFileName(fileName));

        if (!File.Exists(path))
        {
            throw new NotFoundException(
                $"The stored file for this dataset is missing. It may have been removed from disk.");
        }

        Stream stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81_920,
            useAsync: true);

        return Task.FromResult(stream);
    }

    public Task<bool> ExistsAsync(Guid datasetId, string fileName, CancellationToken cancellationToken = default)
    {
        var path = ResolveWithinRoot(GetDatasetDirectory(datasetId), Path.GetFileName(fileName));

        return Task.FromResult(File.Exists(path));
    }

    public Task<long> GetSizeAsync(Guid datasetId, string fileName, CancellationToken cancellationToken = default)
    {
        var path = ResolveWithinRoot(GetDatasetDirectory(datasetId), Path.GetFileName(fileName));
        var info = new FileInfo(path);

        return Task.FromResult(info.Exists ? info.Length : 0L);
    }

    public Task DeleteDatasetAsync(Guid datasetId, CancellationToken cancellationToken = default)
    {
        var directory = GetDatasetDirectory(datasetId);

        if (!Directory.Exists(directory))
        {
            return Task.CompletedTask;
        }

        try
        {
            Directory.Delete(directory, recursive: true);
            _logger.LogInformation("Deleted storage folder for dataset {DatasetId}.", datasetId);
        }
        catch (IOException ex)
        {
            // Usually a file still open elsewhere. The database row is already gone, so the worst
            // case is an orphaned folder — worth logging, not worth failing the request over.
            _logger.LogWarning(ex, "Could not delete the storage folder for dataset {DatasetId}.", datasetId);
        }

        return Task.CompletedTask;
    }

    public string GetAbsolutePath(Guid datasetId, string fileName) =>
        ResolveWithinRoot(GetDatasetDirectory(datasetId), Path.GetFileName(fileName));

    private string GetDatasetDirectory(Guid datasetId) =>
        Path.Combine(_rootPath, "datasets", datasetId.ToString("N"));

    /// <summary>
    /// Combines and fully resolves a path, then confirms it is still inside the storage root.
    /// </summary>
    /// <remarks>
    /// The check is on the resolved path, after symlinks and <c>..</c> segments have been collapsed,
    /// because that is the path the filesystem will actually open. Comparing the unresolved strings
    /// is the version of this check that does not work.
    /// </remarks>
    private string ResolveWithinRoot(string directory, string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new FileValidationException("A file name is required.");
        }

        var candidate = Path.GetFullPath(Path.Combine(directory, fileName));

        if (!candidate.StartsWith(_rootPath, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning(
                "Refused a storage path that resolved outside the storage root: {FileName}",
                fileName);

            throw new FileValidationException("The file name is not valid.");
        }

        return candidate;
    }
}
