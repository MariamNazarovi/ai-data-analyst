using AIDataAnalyst.Application.Models.Query;

namespace AIDataAnalyst.Application.Models.Ai;

/// <summary>
/// The full trace of a natural-language-to-SQL request: the question, the SQL that was generated,
/// what the validator decided, the rows it produced and a plain-language explanation.
/// </summary>
public sealed class SqlGenerationResult
{
    public string Question { get; init; } = string.Empty;

    /// <summary>SQL as generated, before the validator normalised it.</summary>
    public string GeneratedSql { get; init; } = string.Empty;

    /// <summary>SQL as actually executed, with a row limit applied.</summary>
    public string? ExecutedSql { get; init; }

    public bool IsValid { get; init; }

    /// <summary>Populated when <see cref="IsValid"/> is false; names the rule that rejected the query.</summary>
    public string? ValidationError { get; init; }

    public QueryResult? Result { get; init; }

    /// <summary>Plain-language walkthrough of what the query does.</summary>
    public string Explanation { get; init; } = string.Empty;

    public long DurationMs { get; init; }
}
