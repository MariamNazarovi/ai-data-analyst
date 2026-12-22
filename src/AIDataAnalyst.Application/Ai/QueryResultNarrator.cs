using System.Globalization;
using System.Text;
using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Query;

namespace AIDataAnalyst.Application.Ai;

/// <summary>
/// Writes a plain-language answer from a query result without a language model.
/// </summary>
/// <remarks>
/// The counterpart to the composition prompt, used when no model is configured or a call fails.
/// It is deliberately literal — it states the figures and their labels and stops — which is exactly
/// what makes it a safe fallback: it cannot embellish a result it does not understand.
/// </remarks>
public sealed class QueryResultNarrator
{
    public string Narrate(AnalysisPlan plan, string queryDescription, QueryResult result)
    {
        if (result.RowCount == 0)
        {
            return
                $"No rows matched. The query computed the {queryDescription}, but nothing in the dataset satisfied " +
                "the filters. Try removing a condition or checking the spelling of any values you named.";
        }

        // A single value is the common case: one aggregate, one answer.
        if (result.RowCount == 1 && result.Columns.Count == 1)
        {
            var value = FormatValue(result.Rows[0][0]);

            return $"The {queryDescription} is {value}.";
        }

        // A grouped result: name the leaders, then let the table speak.
        if (result.Columns.Count == 2)
        {
            return NarrateGrouped(queryDescription, result);
        }

        var builder = new StringBuilder();

        builder.Append(CultureInfo.InvariantCulture,
            $"The query returned {result.RowCount:N0} row(s) for the {queryDescription}. ");

        builder.Append(CultureInfo.InvariantCulture,
            $"Columns: {string.Join(", ", result.Columns.Select(c => c.Name))}. ");

        if (result.Truncated)
        {
            builder.Append("The result was cut off by the row limit, so this is the first page only. ");
        }

        builder.Append("The full result is in the table below.");

        return builder.ToString();
    }

    private static string NarrateGrouped(string queryDescription, QueryResult result)
    {
        var builder = new StringBuilder();
        var labelColumn = result.Columns[0].Name;
        var valueColumn = result.Columns[1].Name;

        builder.Append(CultureInfo.InvariantCulture,
            $"The {queryDescription} across {result.RowCount:N0} group(s):\n\n");

        foreach (var row in result.Rows.Take(10))
        {
            builder.Append(CultureInfo.InvariantCulture,
                $"• {FormatValue(row[0])}: {FormatValue(row[1])}\n");
        }

        if (result.RowCount > 10)
        {
            builder.Append(CultureInfo.InvariantCulture, $"\n… and {result.RowCount - 10} more.\n");
        }

        var top = result.Rows[0];
        var bottom = result.Rows[^1];

        // The comparison is only meaningful when both ends are numeric and the set is ordered.
        if (result.RowCount > 1
            && TryGetNumber(top[1], out var topValue)
            && TryGetNumber(bottom[1], out var bottomValue)
            && Math.Abs(bottomValue) > double.Epsilon
            && topValue > bottomValue)
        {
            builder.Append(CultureInfo.InvariantCulture,
                $"\n{FormatValue(top[0])} leads on {valueColumn}, at {topValue / bottomValue:0.#}× " +
                $"the value of {FormatValue(bottom[0])} at the other end of this list.");
        }

        if (result.Truncated)
        {
            builder.Append(CultureInfo.InvariantCulture,
                $"\n\nThe result was cut off by the row limit, so more {labelColumn} values may exist.");
        }

        return builder.ToString();
    }

    private static bool TryGetNumber(object? value, out double number)
    {
        switch (value)
        {
            case double d:
                number = d;
                return true;
            case long l:
                number = l;
                return true;
            case int i:
                number = i;
                return true;
            case decimal m:
                number = (double)m;
                return true;
            case string s when double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed):
                number = parsed;
                return true;
            default:
                number = 0;
                return false;
        }
    }

    /// <summary>
    /// Formats a value for prose. Whole numbers keep their thousands separators; fractional values
    /// are shown to a sensible precision rather than to fifteen decimal places.
    /// </summary>
    private static string FormatValue(object? value) => value switch
    {
        null => "no value",
        double d => FormatNumber(d),
        float f => FormatNumber(f),
        decimal m => FormatNumber((double)m),
        long l => l.ToString("N0", CultureInfo.InvariantCulture),
        int i => i.ToString("N0", CultureInfo.InvariantCulture),
        DateTime dt => dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty
    };

    private static string FormatNumber(double value)
    {
        if (Math.Abs(value % 1) < 0.0000001)
        {
            return value.ToString("N0", CultureInfo.InvariantCulture);
        }

        var magnitude = Math.Abs(value);

        return magnitude >= 1
            ? value.ToString("N2", CultureInfo.InvariantCulture)
            : value.ToString("0.####", CultureInfo.InvariantCulture);
    }
}
