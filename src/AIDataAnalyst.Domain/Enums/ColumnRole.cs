namespace AIDataAnalyst.Domain.Enums;

/// <summary>
/// Analytical role of a column. Derived from <see cref="ColumnDataType"/> plus cardinality,
/// and it — not the physical type — decides which statistics and charts make sense.
/// </summary>
public enum ColumnRole
{
    /// <summary>Continuous or discrete measure suitable for aggregation.</summary>
    Numeric = 0,

    /// <summary>Low-cardinality label suitable for grouping.</summary>
    Categorical = 1,

    /// <summary>Temporal column suitable for trend analysis.</summary>
    Temporal = 2,

    /// <summary>Two-valued flag.</summary>
    Boolean = 3,

    /// <summary>High-cardinality free text; not useful for grouping.</summary>
    FreeText = 4,

    /// <summary>Near-unique value per row (surrogate key, order number, e-mail address).</summary>
    Identifier = 5,

    /// <summary>Column is entirely missing.</summary>
    Empty = 6
}
