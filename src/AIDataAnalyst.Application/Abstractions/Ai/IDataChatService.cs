using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Profiling;
using AIDataAnalyst.Application.Models.Query;

namespace AIDataAnalyst.Application.Abstractions.Ai;

/// <summary>Answers a natural-language question about a dataset with a grounded result.</summary>
public interface IDataChatService
{
    Task<ChatAnswer> AskAsync(
        Guid datasetId,
        string question,
        IReadOnlyList<ChatCompletionMessage>? history = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Turns a question into a structured <see cref="AnalysisPlan"/>.
/// </summary>
/// <remarks>
/// The model is asked to classify and extract, never to compute. Its output is a plan referencing
/// column names, which is then checked against the real schema before anything runs.
/// </remarks>
public interface IAnalysisPlanner
{
    Task<PlanningOutcome> PlanAsync(
        string question,
        DatasetSchema schema,
        IReadOnlyList<ChatCompletionMessage>? history = null,
        CancellationToken cancellationToken = default);
}

public sealed record PlanningOutcome(
    AnalysisPlan Plan,
    bool CameFromModel,
    string? FallbackReason,
    int PromptTokens = 0,
    int CompletionTokens = 0);

/// <summary>
/// Compiles a validated plan into parameterised SQL.
/// </summary>
/// <remarks>
/// Column names are resolved to schema entries and quoted as identifiers; every literal from the
/// question becomes a bound parameter. No part of the model's output is concatenated into the
/// statement, which is why a hostile plan cannot become a hostile query.
/// </remarks>
public interface IAnalysisPlanCompiler
{
    /// <summary>Validates a plan against the schema, returning the problem when it does not fit.</summary>
    PlanValidationResult Validate(AnalysisPlan plan, DatasetSchema schema);

    CompiledQuery Compile(AnalysisPlan plan, DatasetSchema schema);
}

public sealed class PlanValidationResult
{
    private PlanValidationResult(bool isValid, string? error)
    {
        IsValid = isValid;
        Error = error;
    }

    public bool IsValid { get; }

    public string? Error { get; }

    public static PlanValidationResult Valid() => new(true, null);

    public static PlanValidationResult Invalid(string error) => new(false, error);
}

public sealed class CompiledQuery
{
    public string Sql { get; init; } = string.Empty;

    public IReadOnlyDictionary<string, object?> Parameters { get; init; } =
        new Dictionary<string, object?>();

    /// <summary>Human-readable description of what the query does, for the audit trail.</summary>
    public string Description { get; init; } = string.Empty;
}

/// <summary>
/// Answers the intents that are served from the stored profile rather than from SQL — data quality,
/// correlations, outliers and schema questions.
/// </summary>
public interface IProfileQuestionAnswerer
{
    /// <summary>Returns the grounded facts for a profile-backed intent, or <c>null</c> if not applicable.</summary>
    string? Answer(AnalysisPlan plan, DatasetProfile profile);
}
