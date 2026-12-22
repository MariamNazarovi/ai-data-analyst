using AIDataAnalyst.Application.Abstractions.Persistence;
using AIDataAnalyst.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace AIDataAnalyst.Infrastructure.Persistence.Repositories;

public sealed class ChatRepository : IChatRepository
{
    private readonly ApplicationDbContext _context;

    public ChatRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public Task<ChatConversation?> GetConversationAsync(Guid id, CancellationToken cancellationToken = default) =>
        _context.ChatConversations.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<ChatConversation?> GetConversationWithMessagesAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        _context.ChatConversations
            .AsNoTracking()
            .Include(c => c.Messages.OrderBy(m => m.CreatedAt))
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ChatConversation>> GetConversationsForDatasetAsync(
        Guid datasetId,
        CancellationToken cancellationToken = default) =>
        await _context.ChatConversations
            .AsNoTracking()
            .Where(c => c.DatasetId == datasetId)
            .Include(c => c.Messages)
            .OrderByDescending(c => c.LastMessageAt)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Returns the tail of a conversation in chronological order.
    /// </summary>
    /// <remarks>
    /// Taking the most recent messages requires ordering descending; returning them for use as
    /// model context requires ascending. The reversal happens here so no caller has to remember it.
    /// </remarks>
    public async Task<IReadOnlyList<ChatMessage>> GetRecentMessagesAsync(
        Guid conversationId,
        int count,
        CancellationToken cancellationToken = default)
    {
        var messages = await _context.ChatMessages
            .AsNoTracking()
            .Where(m => m.ConversationId == conversationId)
            .OrderByDescending(m => m.CreatedAt)
            .Take(count)
            .ToListAsync(cancellationToken);

        messages.Reverse();

        return messages;
    }

    public async Task AddConversationAsync(
        ChatConversation conversation,
        CancellationToken cancellationToken = default) =>
        await _context.ChatConversations.AddAsync(conversation, cancellationToken);

    public async Task AddMessageAsync(ChatMessage message, CancellationToken cancellationToken = default) =>
        await _context.ChatMessages.AddAsync(message, cancellationToken);

    public void Update(ChatConversation conversation) => _context.ChatConversations.Update(conversation);
}
