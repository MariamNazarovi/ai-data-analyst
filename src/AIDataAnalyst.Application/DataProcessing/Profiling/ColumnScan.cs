using AIDataAnalyst.Application.DataProcessing.Parsing;
using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Application.DataProcessing.Profiling;

/// <summary>
/// A column after one pass of parsing: the normalised raw text plus whichever typed projection its
/// inferred type calls for.
/// </summary>
/// <remarks>
/// Built once and reused by every downstream calculation — statistics, outliers, correlations,
/// quality checks and the sandbox insert. Parsing a large column repeatedly for each of those is
/// the obvious way to make profiling slow, so the parse happens exactly once, here.
/// </remarks>
public sealed class ColumnScan
{
    private ColumnScan(
        string name,
        string sqlName,
        int ordinal,
        ColumnDataType dataType,
        ColumnRole role,
        string?[] values,
        double?[]? numericValues,
        DateTime?[]? dateValues,
        bool?[]? booleanValues,
        int missingCount,
        int unparseableCount,
        int uniqueCount)
    {
        Name = name;
        SqlName = sqlName;
        OrdinalPosition = ordinal;
        DataType = dataType;
        Role = role;
        Values = values;
        NumericValues = numericValues;
        DateValues = dateValues;
        BooleanValues = booleanValues;
        MissingCount = missingCount;
        UnparseableCount = unparseableCount;
        UniqueCount = uniqueCount;
    }

    public string Name { get; }

    public string SqlName { get; }

    public int OrdinalPosition { get; }

    public ColumnDataType DataType { get; }

    public ColumnRole Role { get; }

    /// <summary>Trimmed values with missing markers replaced by <c>null</c>. Always populated.</summary>
    public string?[] Values { get; }

    /// <summary>Parsed numbers for numeric columns; <c>null</c> for other types.</summary>
    public double?[]? NumericValues { get; }

    /// <summary>Parsed dates for temporal columns; <c>null</c> for other types.</summary>
    public DateTime?[]? DateValues { get; }

    /// <summary>Parsed booleans for boolean columns; <c>null</c> for other types.</summary>
    public bool?[]? BooleanValues { get; }

    public int MissingCount { get; }

    /// <summary>Values present but not parseable as the column's inferred type.</summary>
    public int UnparseableCount { get; }

    public int UniqueCount { get; }

    public int TotalCount => Values.Length;

    public int NonMissingCount => TotalCount - MissingCount;

    public double MissingPercentage => TotalCount == 0
        ? 0
        : Math.Round(MissingCount * 100d / TotalCount, 2);

    public double UniquePercentage => NonMissingCount == 0
        ? 0
        : Math.Round(UniqueCount * 100d / NonMissingCount, 2);

    /// <summary>Non-null numbers, ready for the statistics calculators.</summary>
    public IReadOnlyList<double> NumericSamples =>
        NumericValues is null
            ? Array.Empty<double>()
            : NumericValues.Where(v => v.HasValue).Select(v => v!.Value).ToArray();

    public IReadOnlyList<DateTime> DateSamples =>
        DateValues is null
            ? Array.Empty<DateTime>()
            : DateValues.Where(v => v.HasValue).Select(v => v!.Value).ToArray();

    /// <summary>Non-missing text values, for frequency analysis.</summary>
    public IReadOnlyList<string> TextSamples =>
        Values.Where(v => v is not null).Select(v => v!).ToArray();

    /// <summary>
    /// Parses one column: normalises missing values, infers the type, and materialises the typed
    /// projection for that type.
    /// </summary>
    public static ColumnScan Create(
        string name,
        string sqlName,
        int ordinal,
        IReadOnlyList<string?> rawValues,
        ColumnTypeInferrer inferrer,
        MissingValuePolicy missingValues)
    {
        var normalised = new string?[rawValues.Count];
        var missingCount = 0;
        var distinct = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < rawValues.Count; i++)
        {
            var value = missingValues.Normalise(rawValues[i]);
            normalised[i] = value;

            if (value is null)
            {
                missingCount++;
            }
            else
            {
                distinct.Add(value);
            }
        }

        var inference = inferrer.Infer(name, normalised);

        double?[]? numeric = null;
        DateTime?[]? dates = null;
        bool?[]? booleans = null;
        var unparseable = 0;

        switch (inference.DataType)
        {
            case ColumnDataType.Integer:
            case ColumnDataType.Decimal:
                numeric = new double?[normalised.Length];
                for (var i = 0; i < normalised.Length; i++)
                {
                    if (normalised[i] is null)
                    {
                        continue;
                    }

                    if (ValueParser.TryParseNumber(normalised[i], out var parsed))
                    {
                        numeric[i] = parsed;
                    }
                    else
                    {
                        unparseable++;
                    }
                }

                break;

            case ColumnDataType.DateTime:
                dates = new DateTime?[normalised.Length];
                for (var i = 0; i < normalised.Length; i++)
                {
                    if (normalised[i] is null)
                    {
                        continue;
                    }

                    if (ValueParser.TryParseDate(normalised[i], out var parsed))
                    {
                        dates[i] = parsed;
                    }
                    else
                    {
                        unparseable++;
                    }
                }

                break;

            case ColumnDataType.Boolean:
                booleans = new bool?[normalised.Length];
                for (var i = 0; i < normalised.Length; i++)
                {
                    if (normalised[i] is null)
                    {
                        continue;
                    }

                    if (ValueParser.TryParseBoolean(normalised[i], out var parsed))
                    {
                        booleans[i] = parsed;
                    }
                    else
                    {
                        unparseable++;
                    }
                }

                break;
        }

        return new ColumnScan(
            name,
            sqlName,
            ordinal,
            inference.DataType,
            inference.Role,
            normalised,
            numeric,
            dates,
            booleans,
            missingCount,
            unparseable,
            distinct.Count);
    }
}
