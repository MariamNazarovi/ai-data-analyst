using AIDataAnalyst.Domain.Entities;

namespace AIDataAnalyst.Application.Abstractions.Persistence;

public interface IChatRepository
{
    Task<ChatConversation?> GetConversationAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Loads a conversation with its messages in chronological order.</summary>
    Task<ChatConversation?> GetConversationWithMessagesAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatConversation>> GetConversationsForDatasetAsync(
        Guid datasetId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the most recent turns of a conversation, oldest first, for use as model context.
    /// </summary>
    Task<IReadOnlyList<ChatMessage>> GetRecentMessagesAsync(
        Guid conversationId,
        int count,
        CancellationToken cancellationToken = default);

    Task AddConversationAsync(ChatConversation conversation, CancellationToken cancellationToken = default);

    Task AddMessageAsync(ChatMessage message, CancellationToken cancellationToken = default);

    void Update(ChatConversation conversation);
}
