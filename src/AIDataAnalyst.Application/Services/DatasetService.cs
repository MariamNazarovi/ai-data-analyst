using System.Security.Cryptography;
using AIDataAnalyst.Application.Abstractions.Analytics;
using AIDataAnalyst.Application.Abstractions.Background;
using AIDataAnalyst.Application.Abstractions.FileProcessing;
using AIDataAnalyst.Application.Abstractions.Persistence;
using AIDataAnalyst.Application.Abstractions.Sandbox;
using AIDataAnalyst.Application.Abstractions.Services;
using AIDataAnalyst.Application.Abstractions.Storage;
using AIDataAnalyst.Application.Common;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.Dtos.Datasets;
using AIDataAnalyst.Application.Mapping;
using AIDataAnalyst.Domain.Entities;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.Domain.Exceptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Application.Services;

/// <summary>
/// The dataset use cases. Controllers delegate here and do nothing else.
/// </summary>
public sealed class DatasetService : IDatasetService
{
    private const int MaxPageSize = 100;
    private const int MaxPreviewPageSize = 200;

    private readonly IDatasetRepository _datasets;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IFileStorage _storage;
    private readonly IUploadValidator _uploadValidator;
    private readonly IBackgroundTaskQueue _queue;
    private readonly IDatasetSandboxReader _sandboxReader;
    private readonly IDatasetSandboxWriter _sandboxWriter;
    private readonly IDatasetProfileReader _profiles;
    private readonly IChartService _charts;
    private readonly AiOptions _aiOptions;
    private readonly ILogger<DatasetService> _logger;

    public DatasetService(
        IDatasetRepository datasets,
        IUnitOfWork unitOfWork,
        IFileStorage storage,
        IUploadValidator uploadValidator,
        IBackgroundTaskQueue queue,
        IDatasetSandboxReader sandboxReader,
        IDatasetSandboxWriter sandboxWriter,
        IDatasetProfileReader profiles,
        IChartService charts,
        IOptions<AiOptions> aiOptions,
        ILogger<DatasetService> logger)
    {
        _datasets = datasets;
        _unitOfWork = unitOfWork;
        _storage = storage;
        _uploadValidator = uploadValidator;
        _queue = queue;
        _sandboxReader = sandboxReader;
        _sandboxWriter = sandboxWriter;
        _profiles = profiles;
        _charts = charts;
        _aiOptions = aiOptions.Value;
        _logger = logger;
    }

    /// <summary>
    /// Validates and stores an upload, then queues profiling.
    /// </summary>
    /// <remarks>
    /// Profiling happens in the background because it is unbounded work: a large file can take
    /// minutes to parse, and holding an HTTP connection open for it would tie up a request thread,
    /// hit a proxy timeout, and give the user a spinner with no progress. The upload call returns as
    /// soon as the bytes are safely on disk, and the client polls the status endpoint.
    /// </remarks>
    public async Task<DatasetDetailDto> UploadAsync(
        DatasetUploadRequest request,
        CancellationToken cancellationToken = default)
    {
        // Validation happens before anything is written, so a rejected file never reaches the disk.
        await using var seekable = await EnsureSeekableAsync(request.Content, cancellationToken);

        var validation = await _uploadValidator.ValidateAsync(
            request.FileName,
            request.SizeBytes,
            seekable,
            cancellationToken);

        seekable.Position = 0;
        var contentHash = await ComputeHashAsync(seekable, cancellationToken);
        seekable.Position = 0;

        var existing = await _datasets.FindByContentHashAsync(contentHash, cancellationToken);

        if (existing is not null)
        {
            _logger.LogInformation(
                "Upload of {FileName} matches existing dataset {DatasetId} by content hash.",
                validation.SanitisedFileName,
                existing.Id);
        }

        var dataset = new Dataset
        {
            FileName = request.FileName,
            StoredFileName = validation.SanitisedFileName,
            FileType = validation.FileType,
            FileSizeBytes = request.SizeBytes,
            ContentHash = contentHash,
            ProcessingStatus = ProcessingStatus.Pending,
            UploadedAt = DateTimeOffset.UtcNow
        };

        var storedName = await _storage.SaveAsync(
            dataset.Id,
            validation.SanitisedFileName,
            seekable,
            cancellationToken);

        dataset.StoredFileName = storedName;

        await _datasets.AddAsync(dataset, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Stored dataset {DatasetId} ({FileType}, {SizeBytes} bytes) and queued it for profiling.",
            dataset.Id,
            dataset.FileType,
            dataset.FileSizeBytes);

        await QueueProcessingAsync(dataset.Id, cancellationToken);

        return ProfileMapper.ToDetailDto(dataset, null);
    }

    private async Task QueueProcessingAsync(Guid datasetId, CancellationToken cancellationToken)
    {
        await _queue.EnqueueAsync(
            new BackgroundWorkItem
            {
                Name = $"profile-dataset-{datasetId}",
                Handler = async (provider, token) =>
                {
                    // A new scope: the request scope that queued this work is long gone by the time
                    // it runs, and its DbContext with it.
                    await using var scope = provider.CreateAsyncScope();

                    var processor = scope.ServiceProvider.GetRequiredService<IDatasetProcessingService>();

                    await processor.ProcessAsync(datasetId, token);
                }
            },
            cancellationToken);
    }

    public async Task<PagedResult<DatasetSummaryDto>> GetPagedAsync(
        int page,
        int pageSize,
        string? search,
        ProcessingStatus? status,
        CancellationToken cancellationToken = default)
    {
        var normalisedPage = Math.Max(1, page);
        var normalisedSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var result = await _datasets.GetPagedAsync(
            normalisedPage,
            normalisedSize,
            search,
            status,
            cancellationToken);

        return new PagedResult<DatasetSummaryDto>(
            result.Items.Select(ProfileMapper.ToSummaryDto).ToArray(),
            result.Page,
            result.PageSize,
            result.TotalCount);
    }

    public async Task<DatasetDetailDto> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var dataset = await _datasets.GetWithColumnsAsync(id, cancellationToken)
                      ?? throw new NotFoundException("Dataset", id);

        // The overview is only available once profiling has finished; the detail page renders
        // without it in the meantime rather than failing.
        var profile = dataset.ProcessingStatus == ProcessingStatus.Completed
            ? await TryReadProfileAsync(id, cancellationToken)
            : null;

        return ProfileMapper.ToDetailDto(dataset, profile);
    }

    public async Task<DatasetStatusDto> GetStatusAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var dataset = await _datasets.GetByIdAsync(id, cancellationToken)
                      ?? throw new NotFoundException("Dataset", id);

        return new DatasetStatusDto
        {
            Id = dataset.Id,
            ProcessingStatus = dataset.ProcessingStatus.ToString(),
            ErrorMessage = dataset.ErrorMessage,
            RowCount = dataset.RowCount,
            ColumnCount = dataset.ColumnCount,
            IsTerminal = dataset.ProcessingStatus is ProcessingStatus.Completed or ProcessingStatus.Failed
        };
    }

    /// <summary>
    /// Returns one page of rows, paged, sorted and filtered in the database.
    /// </summary>
    /// <remarks>
    /// The browser never receives the whole dataset. A million-row file is browsed the same way a
    /// hundred-row one is, and the page size is capped server-side so a crafted request cannot ask
    /// for all of it at once.
    /// </remarks>
    public async Task<DataPreviewDto> GetPreviewAsync(
        Guid id,
        PreviewQuery query,
        CancellationToken cancellationToken = default)
    {
        await EnsureReadyAsync(id, cancellationToken);

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, MaxPreviewPageSize);

        var request = new PreviewRequest
        {
            Page = page,
            PageSize = pageSize,
            Search = query.Search,
            SortColumn = query.SortColumn,
            SortDescending = query.SortDescending
        };

        var result = await _sandboxReader.GetPreviewAsync(id, request, cancellationToken);
        var totalRows = await _sandboxReader.CountRowsAsync(id, query.Search, cancellationToken);

        return new DataPreviewDto
        {
            Columns = result.Columns.Select(c => c.Name).ToArray(),
            Rows = result.Rows,
            Page = page,
            PageSize = pageSize,
            TotalRows = totalRows,
            TotalPages = (int)Math.Ceiling(totalRows / (double)pageSize)
        };
    }

    public async Task<DatasetProfileDto> GetProfileAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var (dataset, profile) = await _profiles.GetDatasetWithProfileAsync(id, cancellationToken);

        return ProfileMapper.ToProfileDto(dataset.Id, dataset.FileName, profile);
    }

    public async Task<ColumnStatisticsDto> GetStatisticsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var profile = await _profiles.GetProfileAsync(id, cancellationToken);
        var columns = profile.Columns.Select(ProfileMapper.ToColumnProfileDto).ToArray();

        return new ColumnStatisticsDto
        {
            DatasetId = id,
            Numeric = columns.Where(c => c.Role == nameof(ColumnRole.Numeric)).ToArray(),
            Categorical = columns
                .Where(c => c.Role is nameof(ColumnRole.Categorical) or nameof(ColumnRole.Boolean))
                .ToArray(),
            Temporal = columns.Where(c => c.Role == nameof(ColumnRole.Temporal)).ToArray()
        };
    }

    public async Task<CorrelationDto> GetCorrelationsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var profile = await _profiles.GetProfileAsync(id, cancellationToken);

        return ProfileMapper.ToCorrelationDto(id, profile.Correlations);
    }

    public async Task<OutlierReportDto> GetOutliersAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var profile = await _profiles.GetProfileAsync(id, cancellationToken);

        return new OutlierReportDto
        {
            DatasetId = id,
            TotalOutlierCount = profile.Outliers.Sum(o => o.IqrOutlierCount),
            Columns = profile.Outliers
                .OrderByDescending(o => o.IqrOutlierPercentage)
                .Select(ProfileMapper.ToOutlierDto)
                .ToArray(),
            MethodNote =
                "Two methods are reported. Interquartile fences flag values outside " +
                "Q1 - 1.5 × IQR and Q3 + 1.5 × IQR; they are robust but flag more points in skewed data. " +
                "The z-score test flags values more than three standard deviations from the mean; it assumes a " +
                "roughly normal distribution. An outlier is a value worth checking, not automatically an error."
        };
    }

    public async Task<ChartCollectionDto> GetChartsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var profile = await _profiles.GetProfileAsync(id, cancellationToken);
        var charts = await _charts.GetChartsAsync(id, profile, cancellationToken);

        return new ChartCollectionDto
        {
            DatasetId = id,
            Charts = charts.Select(ProfileMapper.ToChartDto).ToArray()
        };
    }

    public async Task<DashboardDto> GetDashboardAsync(CancellationToken cancellationToken = default)
    {
        var statistics = await _datasets.GetStatisticsAsync(cancellationToken);
        var recent = await _datasets.GetPagedAsync(1, 5, null, null, cancellationToken);

        return new DashboardDto
        {
            TotalDatasets = statistics.TotalDatasets,
            CompletedDatasets = statistics.CompletedDatasets,
            ProcessingDatasets = statistics.ProcessingDatasets,
            FailedDatasets = statistics.FailedDatasets,
            TotalRows = statistics.TotalRows,
            TotalStorageBytes = statistics.TotalStorageBytes,
            TotalAnalyses = statistics.TotalAnalyses,
            TotalConversations = statistics.TotalConversations,
            AiEnabled = _aiOptions.IsConfigured,
            AiModel = _aiOptions.IsConfigured ? _aiOptions.Model : null,
            RecentDatasets = recent.Items.Select(ProfileMapper.ToSummaryDto).ToArray()
        };
    }

    /// <summary>
    /// Deletes a dataset and everything derived from it.
    /// </summary>
    /// <remarks>
    /// Order matters. The sandbox and stored files go first, because an orphaned database row is
    /// visible and fixable while an orphaned multi-megabyte file on disk is neither. Related rows
    /// are removed by cascade delete configured on the model.
    /// </remarks>
    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var dataset = await _datasets.GetByIdAsync(id, cancellationToken)
                      ?? throw new NotFoundException("Dataset", id);

        await _sandboxWriter.DeleteAsync(id, cancellationToken);
        await _storage.DeleteDatasetAsync(id, cancellationToken);

        _datasets.Remove(dataset);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Deleted dataset {DatasetId} and all derived data.", id);
    }

    private async Task EnsureReadyAsync(Guid id, CancellationToken cancellationToken)
    {
        var dataset = await _datasets.GetByIdAsync(id, cancellationToken)
                      ?? throw new NotFoundException("Dataset", id);

        if (dataset.ProcessingStatus != ProcessingStatus.Completed)
        {
            throw new DatasetNotReadyException(id, dataset.ProcessingStatus);
        }
    }

    private async Task<Models.Profiling.DatasetProfile?> TryReadProfileAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _profiles.GetProfileAsync(id, cancellationToken);
        }
        catch (DomainException ex)
        {
            _logger.LogWarning(
                "Dataset {DatasetId} is marked complete but its profile could not be read: {Reason}",
                id,
                ex.Message);

            return null;
        }
    }

    /// <summary>
    /// Guarantees a seekable stream. The validator inspects the leading bytes and the hash reads the
    /// whole file, so the stream is rewound twice before it is finally written.
    /// </summary>
    private static async Task<Stream> EnsureSeekableAsync(Stream source, CancellationToken cancellationToken)
    {
        if (source.CanSeek)
        {
            source.Position = 0;
            return new NonDisposingStreamWrapper(source);
        }

        var buffer = new MemoryStream();
        await source.CopyToAsync(buffer, cancellationToken);
        buffer.Position = 0;

        return buffer;
    }

    private static async Task<string> ComputeHashAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var sha = SHA256.Create();
        var hash = await sha.ComputeHashAsync(stream, cancellationToken);

        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>
    /// Lets the upload path use <c>await using</c> uniformly without taking ownership of a stream
    /// the caller still owns — the request body, which the framework disposes.
    /// </summary>
    private sealed class NonDisposingStreamWrapper : Stream
    {
        private readonly Stream _inner;

        public NonDisposingStreamWrapper(Stream inner) => _inner = inner;

        public override bool CanRead => _inner.CanRead;

        public override bool CanSeek => _inner.CanSeek;

        public override bool CanWrite => _inner.CanWrite;

        public override long Length => _inner.Length;

        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override void Flush() => _inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            _inner.ReadAsync(buffer, offset, count, cancellationToken);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            _inner.ReadAsync(buffer, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);

        public override void SetLength(long value) => _inner.SetLength(value);

        public override void Write(byte[] buffer, int offset, int count) => _inner.Write(buffer, offset, count);

        protected override void Dispose(bool disposing)
        {
            // Deliberately does not dispose the inner stream.
        }

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
