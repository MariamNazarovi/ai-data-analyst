using AIDataAnalyst.Application.Abstractions.Services;
using AIDataAnalyst.Application.Dtos.Common;
using AIDataAnalyst.Application.Dtos.Datasets;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.Annotations;

namespace AIDataAnalyst.API.Controllers;

/// <summary>Portfolio-level counters for the landing page.</summary>
[Route("api/dashboard")]
[SwaggerTag("Aggregate counts across every dataset.")]
public sealed class DashboardController : ApiControllerBase
{
    private readonly IDatasetService _datasets;

    public DashboardController(IDatasetService datasets)
    {
        _datasets = datasets;
    }

    /// <summary>Returns dataset counts, storage totals and the most recent uploads.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<DashboardDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<DashboardDto>>> Get(CancellationToken cancellationToken)
    {
        return Success(await _datasets.GetDashboardAsync(cancellationToken));
    }
}
