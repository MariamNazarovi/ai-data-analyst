using AIDataAnalyst.Application.Abstractions.Services;
using AIDataAnalyst.Application.Dtos.Chat;
using AIDataAnalyst.Application.Dtos.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Swashbuckle.AspNetCore.Annotations;

namespace AIDataAnalyst.API.Controllers;

/// <summary>Ask questions about a dataset in natural language.</summary>
[Route("api/datasets/{datasetId:guid}/chat")]
[SwaggerTag("Grounded question answering. Every figure comes from a query executed against the dataset.")]
public sealed class ChatController : ApiControllerBase
{
    private readonly IChatService _chat;

    public ChatController(IChatService chat)
    {
        _chat = chat;
    }

    /// <summary>Asks a question and returns a grounded answer.</summary>
    /// <remarks>
    /// The response carries the SQL that ran and the rows it returned alongside the prose, so any
    /// figure in the answer can be checked against the query that produced it.
    /// </remarks>
    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    [ProducesResponseType(typeof(ApiResponse<ChatResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status409Conflict)]
    [SwaggerOperation(Summary = "Ask a question about the dataset")]
    public async Task<ActionResult<ApiResponse<ChatResponseDto>>> Ask(
        Guid datasetId,
        [FromBody] ChatRequestDto request,
        CancellationToken cancellationToken)
    {
        return Success(await _chat.AskAsync(datasetId, request, cancellationToken));
    }

    /// <summary>Lists the conversations for a dataset.</summary>
    [HttpGet("conversations")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ConversationSummaryDto>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ConversationSummaryDto>>>> GetConversations(
        Guid datasetId,
        CancellationToken cancellationToken)
    {
        return Success(await _chat.GetConversationsAsync(datasetId, cancellationToken));
    }

    /// <summary>Returns a conversation with its full message history.</summary>
    [HttpGet("conversations/{conversationId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<ConversationDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<ConversationDetailDto>>> GetConversation(
        Guid datasetId,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        return Success(await _chat.GetConversationAsync(datasetId, conversationId, cancellationToken));
    }

    /// <summary>Returns starter questions built from this dataset's actual columns.</summary>
    [HttpGet("suggestions")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<string>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<string>>>> GetSuggestions(
        Guid datasetId,
        CancellationToken cancellationToken)
    {
        return Success(await _chat.GetSuggestedQuestionsAsync(datasetId, cancellationToken));
    }
}
