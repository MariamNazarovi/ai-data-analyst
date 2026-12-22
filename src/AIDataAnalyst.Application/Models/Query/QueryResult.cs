namespace AIDataAnalyst.Application.Models.Query;

/// <summary>
/// The result of executing SQL against a dataset sandbox. Values are already converted to
/// JSON-friendly primitives so serialisation never depends on a database driver type.
/// </summary>
public sealed class QueryResult
{
    public IReadOnlyList<QueryColumn> Columns { get; init; } = Array.Empty<QueryColumn>();

    public IReadOnlyList<IReadOnlyList<object?>> Rows { get; init; } = Array.Empty<IReadOnlyList<object?>>();

    public int RowCount => Rows.Count;

    /// <summary>True when the row limit cut the result short.</summary>
    public bool Truncated { get; init; }

    public long DurationMs { get; init; }

    /// <summary>The exact SQL that ran, after the validator normalised and limited it.</summary>
    public string Sql { get; init; } = string.Empty;

    public static QueryResult Empty(string sql) => new() { Sql = sql };

    /// <summary>
    /// Compact rendering used when grounding a model answer: a header row followed by data rows.
    /// Deliberately small — the model is given the numbers, not the dataset.
    /// </summary>
    public string ToCompactText(int maxRows = 25)
    {
        if (Columns.Count == 0)
        {
            return "(no columns)";
        }

        var lines = new List<string>(Math.Min(Rows.Count, maxRows) + 1)
        {
            string.Join(" | ", Columns.Select(c => c.Name))
        };

        foreach (var row in Rows.Take(maxRows))
        {
            lines.Add(string.Join(" | ", row.Select(FormatValue)));
        }

        if (Rows.Count > maxRows)
        {
            lines.Add($"... {Rows.Count - maxRows} more row(s)");
        }

        return string.Join('\n', lines);
    }

    private static string FormatValue(object? value) => value switch
    {
        null => "NULL",
        double d => d.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture),
        float f => f.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture),
        decimal m => m.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty
    };
}
