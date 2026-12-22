using AIDataAnalyst.Domain.Common;
using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Domain.Entities;

/// <summary>
/// One turn in a conversation. Assistant turns keep the full audit trail — the structured plan the
/// planner produced, the SQL that was actually executed and the raw result it was given — so every
/// number shown to the user can be traced back to a real query against the dataset.
/// </summary>
public class ChatMessage : EntityBase
{
    public Guid ConversationId { get; set; }

    public ChatConversation? Conversation { get; set; }

    public ChatRole Role { get; set; }

    public string Content { get; set; } = string.Empty;

    /// <summary>Serialised analysis plan the planner produced for a user question.</summary>
    public string? PlanJson { get; set; }

    /// <summary>SQL executed against the read-only analytical sandbox, if any.</summary>
    public string? ExecutedSql { get; set; }

    /// <summary>Serialised tabular result the answer was grounded in.</summary>
    public string? ResultJson { get; set; }

    public InsightGenerator? GeneratedBy { get; set; }

    public long DurationMs { get; set; }
}
