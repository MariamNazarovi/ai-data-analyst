namespace AIDataAnalyst.Application.Configuration;

/// <summary>Execution limits applied to every query that runs against a dataset sandbox.</summary>
public sealed class QuerySafetyOptions
{
    public const string SectionName = "QuerySafety";

    /// <summary>Rows a single query may return. Applied as a SQL limit, not by trimming afterwards.</summary>
    public int MaxRows { get; set; } = 1_000;

    /// <summary>Limit injected when a generated query has none of its own.</summary>
    public int DefaultLimit { get; set; } = 100;

    /// <summary>Wall-clock budget for one query. A runaway join is cancelled, not waited on.</summary>
    public int TimeoutSeconds { get; set; } = 15;

    /// <summary>Maximum characters in a submitted statement.</summary>
    public int MaxSqlLength { get; set; } = 4_000;

    /// <summary>Allow common table expressions. They are read-only, but can be disabled for strictness.</summary>
    public bool AllowCommonTableExpressions { get; set; } = true;
}
