using System.Diagnostics;
using System.Text.Json;
using AIDataAnalyst.Application.Abstractions.FileProcessing;
using AIDataAnalyst.Application.Abstractions.Persistence;
using AIDataAnalyst.Application.Abstractions.Sandbox;
using AIDataAnalyst.Application.Abstractions.Services;
using AIDataAnalyst.Application.Abstractions.Storage;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.DataProcessing.Profiling;
using AIDataAnalyst.Application.Models.Profiling;
using AIDataAnalyst.Domain.Entities;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.Domain.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Application.Services;

/// <summary>
/// Turns a stored file into a profiled, queryable dataset.
/// </summary>
/// <remarks>
/// <para>
/// The pipeline: read the file into memory, parse and profile every column once, materialise the
/// analytical sandbox from the same parse, persist the column metadata and the profile, mark the
/// dataset complete.
/// </para>
/// <para>
/// It runs on the background worker, which shapes the error handling. Nothing here is allowed to
/// throw past the top-level handler, because an unhandled exception in a background service takes
/// the process with it and leaves the dataset stuck in <c>Processing</c> for ever. Every failure
/// path ends with the dataset marked <c>Failed</c> and a message the user can read.
/// </para>
/// </remarks>
public sealed class DatasetProcessingService : IDatasetProcessingService
{
    private readonly IDatasetRepository _datasets;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IFileStorage _storage;
    private readonly ITabularFileReaderFactory _readerFactory;
    private readonly DataProfiler _profiler;
    private readonly IDatasetSandboxWriter _sandbox;
    private readonly DataProcessingOptions _options;
    private readonly ILogger<DatasetProcessingService> _logger;

    public DatasetProcessingService(
        IDatasetRepository datasets,
        IUnitOfWork unitOfWork,
        IFileStorage storage,
        ITabularFileReaderFactory readerFactory,
        DataProfiler profiler,
        IDatasetSandboxWriter sandbox,
        IOptions<DataProcessingOptions> options,
        ILogger<DatasetProcessingService> logger)
    {
        _datasets = datasets;
        _unitOfWork = unitOfWork;
        _storage = storage;
        _readerFactory = readerFactory;
        _profiler = profiler;
        _sandbox = sandbox;
        _options = options.Value;
        _logger = logger;
    }

    public async Task ProcessAsync(Guid datasetId, CancellationToken cancellationToken = default)
    {
        var dataset = await _datasets.GetByIdAsync(datasetId, cancellationToken);

        if (dataset is null)
        {
            // Deleted between being queued and being picked up. Nothing to do, and not an error.
            _logger.LogWarning("Dataset {DatasetId} was queued for processing but no longer exists.", datasetId);
            return;
        }

        var stopwatch = Stopwatch.StartNew();

        dataset.MarkProcessing();
        _datasets.Update(dataset);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        try
        {
            var profile = await RunPipelineAsync(dataset, cancellationToken);

            stopwatch.Stop();

            dataset.ProfileJson = JsonSerializer.Serialize(profile, DatasetProfileReader.SerializerOptions);
            dataset.MarkCompleted(profile.RowCount, profile.ColumnCount, stopwatch.ElapsedMilliseconds);

            _datasets.Update(dataset);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            _logger.LogInformation(
                "Profiled dataset {DatasetId}: {RowCount} rows, {ColumnCount} columns, quality {QualityScore} in {ElapsedMs}ms.",
                datasetId,
                profile.RowCount,
                profile.ColumnCount,
                profile.QualityScore,
                stopwatch.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Host shutdown. Leave the dataset pending so it can be retried, rather than recording
            // a failure that was really an orderly stop.
            _logger.LogInformation("Processing of dataset {DatasetId} was cancelled during shutdown.", datasetId);
            throw;
        }
        catch (DomainException ex)
        {
            // Expected failures — a malformed file, an empty sheet. The message is written for a
            // user and is safe to show them.
            await FailAsync(dataset, ex.Message, stopwatch, cancellationToken);

            _logger.LogWarning(
                "Processing failed for dataset {DatasetId}: {Reason}",
                datasetId,
                ex.Message);
        }
        catch (Exception ex)
        {
            // Unexpected. The user gets a generic message; the detail goes to the log only, because
            // an exception message can carry internal paths or data.
            await FailAsync(
                dataset,
                "An unexpected error occurred while processing this file. Check that it is a valid CSV or Excel " +
                "file with a header row, and try again.",
                stopwatch,
                cancellationToken);

            _logger.LogError(ex, "Unexpected failure processing dataset {DatasetId}.", datasetId);
        }
    }

    private async Task<DatasetProfile> RunPipelineAsync(Dataset dataset, CancellationToken cancellationToken)
    {
        var reader = _readerFactory.GetReader(dataset.FileType);

        await using var stream = await _storage.OpenReadAsync(
            dataset.Id,
            dataset.StoredFileName,
            cancellationToken);

        var data = await reader.ReadAsync(stream, cancellationToken);

        if (data.ColumnCount == 0)
        {
            throw new DatasetProcessingException(
                "No columns were found. The file needs a header row naming each column.");
        }

        if (data.RowCount == 0)
        {
            throw new DatasetProcessingException(
                "The file has a header row but no data rows, so there is nothing to analyse.");
        }

        if (data.Truncated)
        {
            _logger.LogWarning(
                "Dataset {DatasetId} exceeded the {MaxRows} row limit and was truncated for profiling.",
                dataset.Id,
                _options.MaxRows);
        }

        // Columns are parsed once and the result reused for both the profile and the sandbox.
        // Parsing a large file twice is the easy mistake here and doubles the slowest step.
        var scans = _profiler.ScanColumns(data, cancellationToken);
        var profile = _profiler.Profile(data, cancellationToken);

        await _sandbox.MaterialiseAsync(dataset.Id, data, profile.Columns, cancellationToken);

        await PersistColumnsAsync(dataset.Id, profile, scans, cancellationToken);

        return profile;
    }

    /// <summary>
    /// Writes the column metadata as relational rows.
    /// </summary>
    /// <remarks>
    /// The same facts are inside the profile JSON, but as rows they can be indexed, filtered and
    /// joined — "which datasets have a column called revenue" is a query rather than a scan of every
    /// stored document. The JSON stays the source of truth for the deep statistics.
    /// </remarks>
    private async Task PersistColumnsAsync(
        Guid datasetId,
        DatasetProfile profile,
        IReadOnlyList<ColumnScan> scans,
        CancellationToken cancellationToken)
    {
        var columns = profile.Columns.Select(column =>
        {
            var scan = scans.FirstOrDefault(s => s.OrdinalPosition == column.OrdinalPosition);

            return new DatasetColumn
            {
                DatasetId = datasetId,
                Name = column.Name,
                SqlName = column.SqlName,
                OrdinalPosition = column.OrdinalPosition,
                DataType = column.DataType,
                Role = column.Role,
                MissingCount = column.MissingCount,
                MissingPercentage = column.MissingPercentage,
                UniqueCount = column.UniqueCount,
                StatisticsJson = JsonSerializer.Serialize(
                    new
                    {
                        column.Numeric,
                        column.Categorical,
                        column.Temporal,
                        column.Boolean,
                        column.Outliers,
                        UnparseableCount = scan?.UnparseableCount ?? 0
                    },
                    DatasetProfileReader.SerializerOptions)
            };
        });

        await _datasets.ReplaceColumnsAsync(datasetId, columns, cancellationToken);
    }

    private async Task FailAsync(
        Dataset dataset,
        string message,
        Stopwatch stopwatch,
        CancellationToken cancellationToken)
    {
        stopwatch.Stop();
        dataset.MarkFailed(message, stopwatch.ElapsedMilliseconds);
        _datasets.Update(dataset);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            // If even recording the failure fails, the dataset stays in Processing. Log loudly:
            // this is the one state the UI cannot explain to the user on its own.
            _logger.LogError(
                ex,
                "Could not record the processing failure for dataset {DatasetId}; it will remain in Processing.",
                dataset.Id);
        }
    }
}
