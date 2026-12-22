using AIDataAnalyst.Application.Dtos.Chat;

namespace AIDataAnalyst.Application.Abstractions.Services;

public interface IChatService
{
    /// <summary>
    /// Answers a question and persists both turns. Creates the conversation when none is supplied,
    /// so the client does not have to make two calls to start a thread.
    /// </summary>
    Task<ChatResponseDto> AskAsync(
        Guid datasetId,
        ChatRequestDto request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ConversationSummaryDto>> GetConversationsAsync(
        Guid datasetId,
        CancellationToken cancellationToken = default);

    Task<ConversationDetailDto> GetConversationAsync(
        Guid datasetId,
        Guid conversationId,
        CancellationToken cancellationToken = default);

    /// <summary>Starter questions, tailored to what this dataset actually contains.</summary>
    Task<IReadOnlyList<string>> GetSuggestedQuestionsAsync(
        Guid datasetId,
        CancellationToken cancellationToken = default);
}
