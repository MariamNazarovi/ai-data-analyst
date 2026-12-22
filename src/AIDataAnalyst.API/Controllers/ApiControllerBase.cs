using AIDataAnalyst.Application.Common;
using AIDataAnalyst.Application.Dtos.Common;
using Microsoft.AspNetCore.Mvc;

namespace AIDataAnalyst.API.Controllers;

/// <summary>
/// Shared base for the API controllers: the response envelope helpers and the common conventions.
/// </summary>
/// <remarks>
/// Controllers in this project stay thin on purpose — bind, delegate to a use case, wrap the result.
/// Anything that looks like a decision belongs in the application layer, where it can be tested
/// without an HTTP context.
/// </remarks>
[ApiController]
[Produces("application/json")]
[ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ApiResponse), StatusCodes.Status500InternalServerError)]
public abstract class ApiControllerBase : ControllerBase
{
    protected ActionResult<ApiResponse<T>> Success<T>(T data, string message = "Success") =>
        Ok(ApiResponse<T>.Ok(data, message));

    protected ActionResult<ApiResponse<T>> Created<T>(T data, string location, string message = "Created") =>
        base.Created(location, ApiResponse<T>.Ok(data, message));

    /// <summary>
    /// Wraps a page of results, lifting the paging metadata out of the payload so a client can read
    /// it without unwrapping the items.
    /// </summary>
    protected ActionResult<ApiResponse<PagedPayload<T>>> Paged<T>(PagedResult<T> result) =>
        Ok(ApiResponse<PagedPayload<T>>.Ok(new PagedPayload<T>
        {
            Items = result.Items,
            Page = result.Page,
            PageSize = result.PageSize,
            TotalCount = result.TotalCount,
            TotalPages = result.TotalPages,
            HasPrevious = result.HasPrevious,
            HasNext = result.HasNext
        }));
}

/// <summary>The serialised shape of a page of results.</summary>
public sealed class PagedPayload<T>
{
    public IReadOnlyList<T> Items { get; init; } = Array.Empty<T>();

    public int Page { get; init; }

    public int PageSize { get; init; }

    public int TotalCount { get; init; }

    public int TotalPages { get; init; }

    public bool HasPrevious { get; init; }

    public bool HasNext { get; init; }
}
