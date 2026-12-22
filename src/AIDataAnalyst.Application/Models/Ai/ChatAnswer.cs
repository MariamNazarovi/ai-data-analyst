using AIDataAnalyst.Application.Models.Query;
using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Application.Models.Ai;

/// <summary>
/// A grounded answer to a question about a dataset, together with the evidence behind it.
/// </summary>
/// <remarks>
/// <see cref="Result"/> and <see cref="ExecutedSql"/> are returned to the client on purpose. A user
/// who wants to check the assistant can read the SQL that ran and the rows that came back, which is
/// the difference between an analytics tool and a plausible-sounding chatbot.
/// </remarks>
public sealed class ChatAnswer
{
    public string Answer { get; init; } = string.Empty;

    public AnalysisPlan? Plan { get; init; }

    public string? ExecutedSql { get; init; }

    public QueryResult? Result { get; init; }

    public InsightGenerator GeneratedBy { get; init; } = InsightGenerator.Heuristic;

    public string? Model { get; init; }

    public long DurationMs { get; init; }

    /// <summary>Set when the model was configured but a deterministic path answered instead.</summary>
    public string? FallbackReason { get; init; }
}
