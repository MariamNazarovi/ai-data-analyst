namespace AIDataAnalyst.Application.Dtos.Chat;

public sealed class ChatRequestDto
{
    public string Question { get; init; } = string.Empty;

    /// <summary>Existing conversation to continue, or <c>null</c> to start a new one.</summary>
    public Guid? ConversationId { get; init; }
}

/// <summary>
/// An answer plus the evidence behind it. The SQL and the result rows are part of the contract:
/// the user can always check the number.
/// </summary>
public sealed class ChatResponseDto
{
    public Guid ConversationId { get; init; }

    public Guid MessageId { get; init; }

    public string Answer { get; init; } = string.Empty;

    /// <summary>How the question was interpreted, in one line.</summary>
    public string? Interpretation { get; init; }

    public string? ExecutedSql { get; init; }

    public QueryResultDto? Result { get; init; }

    public string GeneratedBy { get; init; } = string.Empty;

    public string? Model { get; init; }

    public long DurationMs { get; init; }

    public string? FallbackReason { get; init; }

    public DateTimeOffset CreatedAt { get; init; }
}

public sealed class QueryResultDto
{
    public IReadOnlyList<string> Columns { get; init; } = Array.Empty<string>();

    public IReadOnlyList<IReadOnlyList<object?>> Rows { get; init; } = Array.Empty<IReadOnlyList<object?>>();

    public int RowCount { get; init; }

    public bool Truncated { get; init; }
}

public sealed class ConversationSummaryDto
{
    public Guid Id { get; init; }

    public string Title { get; init; } = string.Empty;

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset LastMessageAt { get; init; }

    public int MessageCount { get; init; }
}

public sealed class ConversationDetailDto
{
    public Guid Id { get; init; }

    public Guid DatasetId { get; init; }

    public string Title { get; init; } = string.Empty;

    public DateTimeOffset CreatedAt { get; init; }

    public IReadOnlyList<ChatMessageDto> Messages { get; init; } = Array.Empty<ChatMessageDto>();
}

public sealed class ChatMessageDto
{
    public Guid Id { get; init; }

    public string Role { get; init; } = string.Empty;

    public string Content { get; init; } = string.Empty;

    public string? ExecutedSql { get; init; }

    public QueryResultDto? Result { get; init; }

    public string? GeneratedBy { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public long DurationMs { get; init; }
}
