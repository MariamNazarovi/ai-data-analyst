using AIDataAnalyst.Application.Abstractions.Services;
using AIDataAnalyst.Application.Dtos.Common;
using AIDataAnalyst.Application.Dtos.Reports;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Swashbuckle.AspNetCore.Annotations;

namespace AIDataAnalyst.API.Controllers;

/// <summary>Generate and download analysis reports.</summary>
[Route("api/datasets/{datasetId:guid}")]
[SwaggerTag("PDF reports containing the full analysis.")]
public sealed class ReportsController : ApiControllerBase
{
    private readonly IReportService _reports;

    public ReportsController(IReportService reports)
    {
        _reports = reports;
    }

    /// <summary>Generates a PDF report and returns its metadata.</summary>
    /// <remarks>
    /// Returns metadata rather than the file so the client can show the size and generation time
    /// before starting a download, and so a slow generation is not conflated with a slow transfer.
    /// </remarks>
    [HttpPost("generate-report")]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    [ProducesResponseType(typeof(ApiResponse<ReportDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status409Conflict)]
    [SwaggerOperation(Summary = "Generate an analysis report")]
    public async Task<ActionResult<ApiResponse<ReportDto>>> Generate(
        Guid datasetId,
        [FromBody] ReportRequestDto? request,
        CancellationToken cancellationToken)
    {
        var result = await _reports.GenerateAsync(
            datasetId,
            request ?? new ReportRequestDto(),
            cancellationToken);

        return Success(result, "Report generated.");
    }

    /// <summary>Downloads the most recent report, generating one if none exists.</summary>
    [HttpGet("report")]
    [Produces("application/pdf")]
    [ProducesResponseType(typeof(FileResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    [SwaggerOperation(Summary = "Download the analysis report")]
    public async Task<IActionResult> Download(Guid datasetId, CancellationToken cancellationToken)
    {
        var download = await _reports.GetLatestAsync(datasetId, cancellationToken);

        // File() disposes the stream once the response is written.
        return File(download.Content, download.ContentType, download.FileName);
    }
}
