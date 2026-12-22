using AIDataAnalyst.Application.Dtos.Chat;

namespace AIDataAnalyst.Application.Dtos.Sql;

public sealed class SqlQuestionRequestDto
{
    public string Question { get; init; } = string.Empty;
}

public sealed class SqlExecuteRequestDto
{
    public string Sql { get; init; } = string.Empty;
}

/// <summary>
/// The four things the UI shows for a SQL request: the question, the statement, the rows and the
/// explanation — plus the validator's verdict when a statement was refused.
/// </summary>
public sealed class SqlQueryResponseDto
{
    public string Question { get; init; } = string.Empty;

    public string GeneratedSql { get; init; } = string.Empty;

    /// <summary>The statement as executed, after normalisation and row limiting.</summary>
    public string? ExecutedSql { get; init; }

    public bool IsValid { get; init; }

    /// <summary>Why the statement was refused, phrased for a user rather than a log.</summary>
    public string? ValidationError { get; init; }

    public QueryResultDto? Result { get; init; }

    public string Explanation { get; init; } = string.Empty;

    public long DurationMs { get; init; }
}

/// <summary>The queryable schema of a dataset sandbox.</summary>
public sealed class SqlSchemaDto
{
    public Guid DatasetId { get; init; }

    public string TableName { get; init; } = string.Empty;

    public int RowCount { get; init; }

    public IReadOnlyList<SqlColumnDto> Columns { get; init; } = Array.Empty<SqlColumnDto>();

    /// <summary>The rules a statement has to satisfy, shown next to the editor.</summary>
    public IReadOnlyList<string> SafetyRules { get; init; } = Array.Empty<string>();
}

public sealed class SqlColumnDto
{
    public string Name { get; init; } = string.Empty;

    public string SqlName { get; init; } = string.Empty;

    public string SqlType { get; init; } = string.Empty;

    public string Role { get; init; } = string.Empty;
}
