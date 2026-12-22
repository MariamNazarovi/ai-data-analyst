namespace AIDataAnalyst.Application.Models.Tabular;

/// <summary>
/// An in-memory rectangular table exactly as it was read from the source file: headers plus rows
/// of raw strings. Nothing is coerced at this stage — type inference happens later and separately,
/// so the raw text is always available to explain why a value failed to parse.
/// </summary>
public sealed class TabularData
{
    public TabularData(IReadOnlyList<string> headers, IReadOnlyList<string?[]> rows, bool truncated = false)
    {
        Headers = headers;
        Rows = rows;
        Truncated = truncated;
    }

    public IReadOnlyList<string> Headers { get; }

    public IReadOnlyList<string?[]> Rows { get; }

    /// <summary>True when the file had more rows than the configured processing limit.</summary>
    public bool Truncated { get; }

    public int RowCount => Rows.Count;

    public int ColumnCount => Headers.Count;

    /// <summary>
    /// Returns every value in a column, substituting <c>null</c> for ragged rows that stop short.
    /// </summary>
    public string?[] GetColumnValues(int ordinal)
    {
        var values = new string?[Rows.Count];
        for (var i = 0; i < Rows.Count; i++)
        {
            var row = Rows[i];
            values[i] = ordinal < row.Length ? row[ordinal] : null;
        }

        return values;
    }
}
