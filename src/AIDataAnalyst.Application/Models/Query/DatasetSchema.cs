using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Application.Models.Query;

/// <summary>
/// The schema of a dataset sandbox, in the shape needed to build and validate queries: the single
/// allowed table plus its columns with both their display and SQL identifiers.
/// </summary>
public sealed class DatasetSchema
{
    public DatasetSchema(string tableName, IReadOnlyList<SchemaColumn> columns, int rowCount)
    {
        TableName = tableName;
        Columns = columns;
        RowCount = rowCount;
    }

    /// <summary>The only table a generated query is permitted to reference.</summary>
    public string TableName { get; }

    public IReadOnlyList<SchemaColumn> Columns { get; }

    public int RowCount { get; }

    public SchemaColumn? FindColumn(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var trimmed = name.Trim().Trim('"', '[', ']', '`');

        return Columns.FirstOrDefault(c =>
                   string.Equals(c.SqlName, trimmed, StringComparison.OrdinalIgnoreCase))
               ?? Columns.FirstOrDefault(c =>
                   string.Equals(c.Name, trimmed, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Renders the schema as a CREATE TABLE sketch for the SQL-generation prompt.</summary>
    public string ToPromptText()
    {
        var lines = Columns.Select(c =>
            $"  \"{c.SqlName}\" {c.SqlType}  -- {c.Role}, {c.NonMissingCount} non-null values" +
            (c.SampleValues.Count > 0 ? $", e.g. {string.Join(", ", c.SampleValues.Take(3))}" : string.Empty));

        return $"CREATE TABLE \"{TableName}\" (\n{string.Join(",\n", lines)}\n);\n-- {RowCount} rows";
    }
}

/// <summary>One column of a <see cref="DatasetSchema"/>.</summary>
public sealed class SchemaColumn
{
    /// <summary>Original header, as the user sees it in the UI.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Identifier used in the sandbox table.</summary>
    public string SqlName { get; init; } = string.Empty;

    /// <summary>SQLite storage class: <c>INTEGER</c>, <c>REAL</c> or <c>TEXT</c>.</summary>
    public string SqlType { get; init; } = "TEXT";

    public ColumnDataType DataType { get; init; }

    public ColumnRole Role { get; init; }

    public int NonMissingCount { get; init; }

    public IReadOnlyList<string> SampleValues { get; init; } = Array.Empty<string>();

    public bool IsAggregatable => Role == ColumnRole.Numeric;

    public bool IsGroupable => Role is ColumnRole.Categorical or ColumnRole.Boolean or ColumnRole.Temporal;
}
