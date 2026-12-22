using AIDataAnalyst.Application.Abstractions.Services;
using AIDataAnalyst.Application.Dtos.Common;
using AIDataAnalyst.Application.Dtos.Sql;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Swashbuckle.AspNetCore.Annotations;

namespace AIDataAnalyst.API.Controllers;

/// <summary>Natural-language SQL generation and execution against a dataset.</summary>
/// <remarks>
/// Every statement, whether generated or user-written, is checked by the safety validator and
/// executed on a read-only connection to a single-table sandbox holding only this dataset. The
/// application database is not reachable from these endpoints.
/// </remarks>
[Route("api/datasets/{datasetId:guid}/sql")]
[SwaggerTag("Generate, validate and run read-only SQL against a dataset sandbox.")]
public sealed class SqlController : ApiControllerBase
{
    private readonly ISqlAnalysisService _sql;

    public SqlController(ISqlAnalysisService sql)
    {
        _sql = sql;
    }

    /// <summary>Generates SQL from a question, runs it and explains it.</summary>
    /// <remarks>
    /// A statement refused by the validator returns 200 with <c>isValid: false</c> and the rule that
    /// refused it. The request succeeded; the query was declined, and the client shows the reason.
    /// </remarks>
    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    [ProducesResponseType(typeof(ApiResponse<SqlQueryResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status409Conflict)]
    [SwaggerOperation(Summary = "Generate SQL from a question")]
    public async Task<ActionResult<ApiResponse<SqlQueryResponseDto>>> Ask(
        Guid datasetId,
        [FromBody] SqlQuestionRequestDto request,
        CancellationToken cancellationToken)
    {
        return Success(await _sql.AskAsync(datasetId, request, cancellationToken));
    }

    /// <summary>Validates and runs a statement the user wrote.</summary>
    [HttpPost("execute")]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    [ProducesResponseType(typeof(ApiResponse<SqlQueryResponseDto>), StatusCodes.Status200OK)]
    [SwaggerOperation(Summary = "Run a SQL query")]
    public async Task<ActionResult<ApiResponse<SqlQueryResponseDto>>> Execute(
        Guid datasetId,
        [FromBody] SqlExecuteRequestDto request,
        CancellationToken cancellationToken)
    {
        return Success(await _sql.RunAsync(datasetId, request, cancellationToken));
    }

    /// <summary>Returns the queryable schema and the safety rules applied to every statement.</summary>
    [HttpGet("schema")]
    [ProducesResponseType(typeof(ApiResponse<SqlSchemaDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<SqlSchemaDto>>> GetSchema(
        Guid datasetId,
        CancellationToken cancellationToken)
    {
        return Success(await _sql.GetSchemaAsync(datasetId, cancellationToken));
    }
}
