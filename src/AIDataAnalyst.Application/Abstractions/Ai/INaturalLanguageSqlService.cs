using AIDataAnalyst.Application.Models.Ai;

namespace AIDataAnalyst.Application.Abstractions.Ai;

/// <summary>
/// Generates SQL from a question, validates it, runs it against the dataset sandbox and explains it.
/// </summary>
/// <remarks>
/// Deliberately a separate feature from chat. Chat constrains the model to a fixed plan shape;
/// this endpoint lets it write real SQL, which is more expressive and correspondingly more
/// dangerous, so it is gated by the safety validator and executed only against the read-only
/// per-dataset sandbox.
/// </remarks>
public interface INaturalLanguageSqlService
{
    Task<SqlGenerationResult> GenerateAndExecuteAsync(
        Guid datasetId,
        string question,
        CancellationToken cancellationToken = default);

    /// <summary>Validates and runs a statement the user wrote or edited, then explains it.</summary>
    Task<SqlGenerationResult> ExecuteUserSqlAsync(
        Guid datasetId,
        string sql,
        CancellationToken cancellationToken = default);
}
