using AIDataAnalyst.Application.Models.Query;

namespace AIDataAnalyst.Application.Abstractions.Sandbox;

/// <summary>
/// Decides whether a SQL statement may be executed against a dataset sandbox.
/// </summary>
/// <remarks>
/// This is one layer of three, and deliberately not the one carrying the weight. The real guarantee
/// is structural: generated SQL runs against a per-dataset, single-table SQLite file opened
/// read-only, so there is nothing else to reach and no way to write. On top of that, this validator
/// constrains the statement shape — one statement, SELECT or a CTE ending in one, no comments, no
/// statement-modifying keyword, function calls drawn from an allow-list, and table references
/// resolving to the dataset table. Execution then adds a row limit and a timeout.
/// </remarks>
public interface ISqlSafetyValidator
{
    /// <summary>
    /// Validates a statement against a schema and returns the normalised text to execute.
    /// Never throws for invalid SQL — an invalid query is an expected outcome, reported to the user.
    /// </summary>
    SqlValidationResult Validate(string sql, DatasetSchema schema);
}

public sealed class SqlValidationResult
{
    private SqlValidationResult(bool isValid, string? normalisedSql, string? error, string? violatedRule)
    {
        IsValid = isValid;
        NormalisedSql = normalisedSql;
        Error = error;
        ViolatedRule = violatedRule;
    }

    public bool IsValid { get; }

    /// <summary>The statement to execute: trimmed, single-statement, with a row limit applied.</summary>
    public string? NormalisedSql { get; }

    /// <summary>User-facing reason the statement was refused.</summary>
    public string? Error { get; }

    /// <summary>Stable rule identifier, for logging and tests.</summary>
    public string? ViolatedRule { get; }

    public static SqlValidationResult Valid(string normalisedSql) => new(true, normalisedSql, null, null);

    public static SqlValidationResult Invalid(string rule, string error) => new(false, null, error, rule);
}
