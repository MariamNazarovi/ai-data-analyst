using AIDataAnalyst.Application.Abstractions.Services;
using AIDataAnalyst.Application.Dtos.Analysis;
using AIDataAnalyst.Application.Dtos.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Swashbuckle.AspNetCore.Annotations;

namespace AIDataAnalyst.API.Controllers;

/// <summary>AI analysis of a profiled dataset.</summary>
[Route("api/datasets/{datasetId:guid}")]
[SwaggerTag("Narrative analysis: executive summary, insights, quality findings, trends and recommendations.")]
public sealed class AnalysisController : ApiControllerBase
{
    private readonly IAnalysisService _analyses;

    public AnalysisController(IAnalysisService analyses)
    {
        _analyses = analyses;
    }

    /// <summary>Runs an analysis, or returns the stored one.</summary>
    /// <remarks>
    /// The profile a dataset is analysed from never changes, so a stored analysis is returned unless
    /// <c>forceRefresh</c> is set. The response records whether the narrative came from a language
    /// model or the built-in deterministic generator.
    /// </remarks>
    [HttpPost("analyze")]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    [ProducesResponseType(typeof(ApiResponse<AnalysisDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status409Conflict)]
    [SwaggerOperation(Summary = "Analyse a dataset")]
    public async Task<ActionResult<ApiResponse<AnalysisDto>>> Analyse(
        Guid datasetId,
        [FromBody] AnalyseRequestDto? request,
        CancellationToken cancellationToken)
    {
        var result = await _analyses.AnalyseAsync(
            datasetId,
            request?.ForceRefresh ?? false,
            cancellationToken);

        return Success(result);
    }

    /// <summary>Returns the most recent stored analysis, if there is one.</summary>
    [HttpGet("analysis")]
    [ProducesResponseType(typeof(ApiResponse<AnalysisDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<AnalysisDto>>> GetLatest(
        Guid datasetId,
        CancellationToken cancellationToken)
    {
        var analysis = await _analyses.GetLatestAsync(datasetId, cancellationToken);

        if (analysis is null)
        {
            // A dataset that has never been analysed is a normal state, not an error condition —
            // but the client still needs to distinguish it from an empty analysis.
            return NotFound(ApiResponse.Fail(
                "This dataset has not been analysed yet. Call POST /analyze to run one.",
                "analysis_not_found"));
        }

        return Success(analysis);
    }
}
