using System.Text.Json;
using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.Abstractions.Persistence;
using AIDataAnalyst.Application.Abstractions.Services;
using AIDataAnalyst.Application.Dtos.Chat;
using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Query;
using AIDataAnalyst.Domain.Entities;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace AIDataAnalyst.Application.Services;

/// <summary>
/// Persists conversations and delegates the answering to the grounded chat pipeline.
/// </summary>
public sealed class ChatService : IChatService
{
    private const int MaxTitleLength = 80;
    private const int HistoryTurns = 6;

    private readonly IChatRepository _conversations;
    private readonly IDatasetRepository _datasets;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDataChatService _chat;
    private readonly IDatasetProfileReader _profiles;
    private readonly ILogger<ChatService> _logger;

    public ChatService(
        IChatRepository conversations,
        IDatasetRepository datasets,
        IUnitOfWork unitOfWork,
        IDataChatService chat,
        IDatasetProfileReader profiles,
        ILogger<ChatService> logger)
    {
        _conversations = conversations;
        _datasets = datasets;
        _unitOfWork = unitOfWork;
        _chat = chat;
        _profiles = profiles;
        _logger = logger;
    }

    public async Task<ChatResponseDto> AskAsync(
        Guid datasetId,
        ChatRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var dataset = await _datasets.GetByIdAsync(datasetId, cancellationToken)
                      ?? throw new NotFoundException("Dataset", datasetId);

        if (dataset.ProcessingStatus != ProcessingStatus.Completed)
        {
            throw new DatasetNotReadyException(datasetId, dataset.ProcessingStatus);
        }

        var conversation = await ResolveConversationAsync(datasetId, request, cancellationToken);
        var history = await BuildHistoryAsync(conversation.Id, cancellationToken);

        var userMessage = new ChatMessage
        {
            ConversationId = conversation.Id,
            Role = ChatRole.User,
            Content = request.Question.Trim()
        };

        await _conversations.AddMessageAsync(userMessage, cancellationToken);

        var answer = await _chat.AskAsync(datasetId, request.Question, history, cancellationToken);

        var assistantMessage = new ChatMessage
        {
            ConversationId = conversation.Id,
            Role = ChatRole.Assistant,
            Content = answer.Answer,
            PlanJson = answer.Plan is null
                ? null
                : JsonSerializer.Serialize(answer.Plan, DatasetProfileReader.SerializerOptions),
            ExecutedSql = answer.ExecutedSql,
            ResultJson = answer.Result is null
                ? null
                : JsonSerializer.Serialize(ToResultDto(answer.Result), DatasetProfileReader.SerializerOptions),
            GeneratedBy = answer.GeneratedBy,
            DurationMs = answer.DurationMs
        };

        await _conversations.AddMessageAsync(assistantMessage, cancellationToken);

        conversation.LastMessageAt = DateTimeOffset.UtcNow;
        _conversations.Update(conversation);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Answered a question on dataset {DatasetId} in {DurationMs}ms via {GeneratedBy}.",
            datasetId,
            answer.DurationMs,
            answer.GeneratedBy);

        return new ChatResponseDto
        {
            ConversationId = conversation.Id,
            MessageId = assistantMessage.Id,
            Answer = answer.Answer,
            Interpretation = answer.Plan?.Interpretation,
            ExecutedSql = answer.ExecutedSql,
            Result = answer.Result is null ? null : ToResultDto(answer.Result),
            GeneratedBy = answer.GeneratedBy.ToString(),
            Model = answer.Model,
            DurationMs = answer.DurationMs,
            FallbackReason = answer.FallbackReason,
            CreatedAt = assistantMessage.CreatedAt
        };
    }

    public async Task<IReadOnlyList<ConversationSummaryDto>> GetConversationsAsync(
        Guid datasetId,
        CancellationToken cancellationToken = default)
    {
        var conversations = await _conversations.GetConversationsForDatasetAsync(datasetId, cancellationToken);

        return conversations
            .Select(c => new ConversationSummaryDto
            {
                Id = c.Id,
                Title = c.Title,
                CreatedAt = c.CreatedAt,
                LastMessageAt = c.LastMessageAt,
                MessageCount = c.Messages.Count
            })
            .ToArray();
    }

    public async Task<ConversationDetailDto> GetConversationAsync(
        Guid datasetId,
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        var conversation = await _conversations.GetConversationWithMessagesAsync(conversationId, cancellationToken)
                           ?? throw new NotFoundException("Conversation", conversationId);

        // Guard against reading another dataset's conversation by guessing an id.
        if (conversation.DatasetId != datasetId)
        {
            throw new NotFoundException("Conversation", conversationId);
        }

        return new ConversationDetailDto
        {
            Id = conversation.Id,
            DatasetId = conversation.DatasetId,
            Title = conversation.Title,
            CreatedAt = conversation.CreatedAt,
            Messages = conversation.Messages
                .OrderBy(m => m.CreatedAt)
                .Select(ToMessageDto)
                .ToArray()
        };
    }

    /// <summary>
    /// Suggested questions, built from what this dataset actually contains.
    /// </summary>
    /// <remarks>
    /// Generic prompts ("what are the key insights?") teach the user nothing about their data. Using
    /// real column names shows what the assistant can do and gives every suggestion a good chance of
    /// producing a real answer rather than an apology.
    /// </remarks>
    public async Task<IReadOnlyList<string>> GetSuggestedQuestionsAsync(
        Guid datasetId,
        CancellationToken cancellationToken = default)
    {
        var profile = await _profiles.GetProfileAsync(datasetId, cancellationToken);

        var suggestions = new List<string>();

        var numeric = profile.Columns.FirstOrDefault(c => c.Role == ColumnRole.Numeric);
        var categorical = profile.Columns.FirstOrDefault(c =>
            c.Role == ColumnRole.Categorical && c.UniqueCount is > 1 and <= 30);
        var temporal = profile.Columns.FirstOrDefault(c => c.Role == ColumnRole.Temporal);

        if (numeric is not null)
        {
            suggestions.Add($"What is the average {numeric.Name}?");
        }

        if (numeric is not null && categorical is not null)
        {
            suggestions.Add($"Which {categorical.Name} has the highest total {numeric.Name}?");
            suggestions.Add($"Show the average {numeric.Name} by {categorical.Name}");
        }
        else if (categorical is not null)
        {
            suggestions.Add($"What is the breakdown by {categorical.Name}?");
        }

        if (temporal is not null && numeric is not null)
        {
            suggestions.Add($"How did {numeric.Name} change over time?");
        }

        suggestions.Add("Are there any data quality problems?");
        suggestions.Add("Which columns are most correlated?");
        suggestions.Add("What are the biggest outliers?");

        return suggestions.Distinct(StringComparer.Ordinal).Take(7).ToArray();
    }

    private async Task<ChatConversation> ResolveConversationAsync(
        Guid datasetId,
        ChatRequestDto request,
        CancellationToken cancellationToken)
    {
        if (request.ConversationId is { } id)
        {
            var existing = await _conversations.GetConversationAsync(id, cancellationToken);

            if (existing is not null && existing.DatasetId == datasetId)
            {
                return existing;
            }

            throw new NotFoundException("Conversation", id);
        }

        // Starting a thread implicitly saves the client a round trip and means a first question
        // always works, whether or not the UI remembered to create a conversation first.
        var conversation = new ChatConversation
        {
            DatasetId = datasetId,
            Title = BuildTitle(request.Question),
            LastMessageAt = DateTimeOffset.UtcNow
        };

        await _conversations.AddConversationAsync(conversation, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return conversation;
    }

    /// <summary>
    /// Builds the model-facing history: recent turns only, so a long thread does not grow the
    /// prompt without bound while follow-up questions still resolve against what came before.
    /// </summary>
    private async Task<IReadOnlyList<ChatCompletionMessage>> BuildHistoryAsync(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var messages = await _conversations.GetRecentMessagesAsync(
            conversationId,
            HistoryTurns * 2,
            cancellationToken);

        return messages
            .Select(m => new ChatCompletionMessage(
                m.Role == ChatRole.User ? ChatCompletionMessage.UserRole : ChatCompletionMessage.AssistantRole,
                m.Content))
            .ToArray();
    }

    private static string BuildTitle(string question)
    {
        var trimmed = question.Trim().ReplaceLineEndings(" ");

        return trimmed.Length <= MaxTitleLength ? trimmed : trimmed[..MaxTitleLength].TrimEnd() + "…";
    }

    private static ChatMessageDto ToMessageDto(ChatMessage message) => new()
    {
        Id = message.Id,
        Role = message.Role.ToString(),
        Content = message.Content,
        ExecutedSql = message.ExecutedSql,
        Result = DeserialiseResult(message.ResultJson),
        GeneratedBy = message.GeneratedBy?.ToString(),
        CreatedAt = message.CreatedAt,
        DurationMs = message.DurationMs
    };

    private static QueryResultDto ToResultDto(QueryResult result) => new()
    {
        Columns = result.Columns.Select(c => c.Name).ToArray(),
        Rows = result.Rows,
        RowCount = result.RowCount,
        Truncated = result.Truncated
    };

    private static QueryResultDto? DeserialiseResult(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<QueryResultDto>(json, DatasetProfileReader.SerializerOptions);
        }
        catch (JsonException)
        {
            // A stored result written by an older shape should not break the whole conversation view.
            return null;
        }
    }
}
