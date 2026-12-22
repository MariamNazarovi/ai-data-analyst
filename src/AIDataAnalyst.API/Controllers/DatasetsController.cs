using AIDataAnalyst.Application.Abstractions.Services;
using AIDataAnalyst.Application.Dtos.Common;
using AIDataAnalyst.Application.Dtos.Datasets;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.Domain.Exceptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Swashbuckle.AspNetCore.Annotations;

namespace AIDataAnalyst.API.Controllers;

/// <summary>Upload, browse and profile datasets.</summary>
[Route("api/datasets")]
[SwaggerTag("Upload datasets and read the statistics computed from them.")]
public sealed class DatasetsController : ApiControllerBase
{
    private readonly IDatasetService _datasets;

    public DatasetsController(IDatasetService datasets)
    {
        _datasets = datasets;
    }

    /// <summary>Uploads a CSV or Excel file and queues it for profiling.</summary>
    /// <remarks>
    /// Returns 202 Accepted, not 201: the dataset exists, but its statistics do not yet. Poll
    /// <c>GET /api/datasets/{id}/status</c> until the status is Completed or Failed.
    /// </remarks>
    [HttpPost("upload")]
    [EnableRateLimiting(RateLimitPolicies.Upload)]
    [ProducesResponseType(typeof(ApiResponse<DatasetDetailDto>), StatusCodes.Status202Accepted)]
    [SwaggerOperation(Summary = "Upload a dataset", Description = "Accepts .csv and .xlsx files.")]
    public async Task<ActionResult<ApiResponse<DatasetDetailDto>>> Upload(
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            throw new FileValidationException("No file was uploaded. Attach a .csv or .xlsx file.");
        }

        await using var stream = file.OpenReadStream();

        var result = await _datasets.UploadAsync(
            new DatasetUploadRequest
            {
                FileName = file.FileName,
                SizeBytes = file.Length,
                Content = stream,
                ContentType = file.ContentType
            },
            cancellationToken);

        return Accepted(
            $"/api/datasets/{result.Id}",
            ApiResponse<DatasetDetailDto>.Ok(result, "Upload accepted. Profiling has been queued."));
    }

    /// <summary>Lists datasets, newest first.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedPayload<DatasetSummaryDto>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<PagedPayload<DatasetSummaryDto>>>> GetAll(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery] ProcessingStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var result = await _datasets.GetPagedAsync(page, pageSize, search, status, cancellationToken);

        return Paged(result);
    }

    /// <summary>Returns a dataset with its columns and headline counts.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<DatasetDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<DatasetDetailDto>>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        return Success(await _datasets.GetByIdAsync(id, cancellationToken));
    }

    /// <summary>Returns processing status only. Intended for polling after an upload.</summary>
    [HttpGet("{id:guid}/status")]
    [ProducesResponseType(typeof(ApiResponse<DatasetStatusDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<DatasetStatusDto>>> GetStatus(
        Guid id,
        CancellationToken cancellationToken)
    {
        return Success(await _datasets.GetStatusAsync(id, cancellationToken));
    }

    /// <summary>Returns one page of rows, paged and sorted in the database.</summary>
    [HttpGet("{id:guid}/preview")]
    [ProducesResponseType(typeof(ApiResponse<DataPreviewDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<DataPreviewDto>>> GetPreview(
        Guid id,
        [FromQuery] PreviewQuery query,
        CancellationToken cancellationToken)
    {
        return Success(await _datasets.GetPreviewAsync(id, query, cancellationToken));
    }

    /// <summary>Returns the complete computed profile: columns, statistics and quality issues.</summary>
    [HttpGet("{id:guid}/profile")]
    [ProducesResponseType(typeof(ApiResponse<DatasetProfileDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<DatasetProfileDto>>> GetProfile(
        Guid id,
        CancellationToken cancellationToken)
    {
        return Success(await _datasets.GetProfileAsync(id, cancellationToken));
    }

    /// <summary>Returns per-column statistics grouped by column role.</summary>
    [HttpGet("{id:guid}/statistics")]
    [ProducesResponseType(typeof(ApiResponse<ColumnStatisticsDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<ColumnStatisticsDto>>> GetStatistics(
        Guid id,
        CancellationToken cancellationToken)
    {
        return Success(await _datasets.GetStatisticsAsync(id, cancellationToken));
    }

    /// <summary>Returns the Pearson correlation matrix and the strongest pairs.</summary>
    [HttpGet("{id:guid}/correlations")]
    [ProducesResponseType(typeof(ApiResponse<CorrelationDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<CorrelationDto>>> GetCorrelations(
        Guid id,
        CancellationToken cancellationToken)
    {
        return Success(await _datasets.GetCorrelationsAsync(id, cancellationToken));
    }

    /// <summary>Returns outliers per numeric column, by both the IQR and z-score methods.</summary>
    [HttpGet("{id:guid}/outliers")]
    [ProducesResponseType(typeof(ApiResponse<OutlierReportDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<OutlierReportDto>>> GetOutliers(
        Guid id,
        CancellationToken cancellationToken)
    {
        return Success(await _datasets.GetOutliersAsync(id, cancellationToken));
    }

    /// <summary>
    /// Returns ready-to-render charts chosen from the column roles.
    /// </summary>
    /// <remarks>
    /// Each chart is a type from a fixed enum plus its aggregated data points. No chart code or
    /// library configuration is generated, and no language model is involved in choosing them.
    /// </remarks>
    [HttpGet("{id:guid}/charts")]
    [ProducesResponseType(typeof(ApiResponse<ChartCollectionDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<ChartCollectionDto>>> GetCharts(
        Guid id,
        CancellationToken cancellationToken)
    {
        return Success(await _datasets.GetChartsAsync(id, cancellationToken));
    }

    /// <summary>Deletes a dataset, its stored file, its sandbox and every derived record.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse>> Delete(Guid id, CancellationToken cancellationToken)
    {
        await _datasets.DeleteAsync(id, cancellationToken);

        return Ok(ApiResponse.Ok("Dataset deleted."));
    }
}
