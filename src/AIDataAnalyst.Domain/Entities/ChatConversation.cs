using AIDataAnalyst.Domain.Common;

namespace AIDataAnalyst.Domain.Entities;

/// <summary>A question-and-answer thread scoped to a single dataset.</summary>
public class ChatConversation : EntityBase
{
    public Guid DatasetId { get; set; }

    public Dataset? Dataset { get; set; }

    /// <summary>Derived from the first user question so the conversation list stays readable.</summary>
    public string Title { get; set; } = "New conversation";

    public DateTimeOffset LastMessageAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<ChatMessage> Messages { get; set; } = new List<ChatMessage>();
}
