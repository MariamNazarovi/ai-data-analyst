using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Application.DataProcessing.Parsing;

/// <summary>
/// Infers the physical type and analytical role of a column from its values.
/// </summary>
/// <remarks>
/// Two decisions matter here. First, classification is by majority rather than unanimity: a numeric
/// column with a handful of typos is still a numeric column, and the stray values are reported as a
/// quality issue instead of silently demoting the whole column to text. Second, the analytical role
/// is decided separately from the physical type, because they genuinely differ — an integer
/// customer id and an integer quantity are both integers, but only one of them is worth averaging.
/// </remarks>
public sealed class ColumnTypeInferrer
{
    /// <summary>Share of non-missing values that must parse for a type to be accepted.</summary>
    private const double TypeAcceptanceThreshold = 0.9d;

    private readonly DataProcessingOptions _options;
    private readonly MissingValuePolicy _missingValues;

    public ColumnTypeInferrer(DataProcessingOptions options, MissingValuePolicy missingValues)
    {
        _options = options;
        _missingValues = missingValues;
    }

    /// <summary>Infers type and role for a column, sampling values rather than scanning all of them.</summary>
    public ColumnTypeInference Infer(string columnName, IReadOnlyList<string?> values)
    {
        var sample = TakeStridedSample(values, _options.TypeInferenceSampleSize);

        var nonMissing = 0;
        var numeric = 0;
        var integral = 0;
        var date = 0;
        var boolean = 0;

        foreach (var value in sample)
        {
            if (_missingValues.IsMissing(value))
            {
                continue;
            }

            nonMissing++;

            if (ValueParser.TryParseBoolean(value, out _))
            {
                boolean++;
            }

            if (ValueParser.TryParseNumber(value, out _, out var isIntegral))
            {
                numeric++;
                if (isIntegral)
                {
                    integral++;
                }
            }
            else if (ValueParser.TryParseDate(value, out _))
            {
                // Only tried when the value is not a number, matching the precedence used below.
                date++;
            }
        }

        if (nonMissing == 0)
        {
            return new ColumnTypeInference(ColumnDataType.Empty, ColumnRole.Empty, 0, 0);
        }

        var dataType = ClassifyDataType(nonMissing, numeric, integral, date, boolean);
        var (uniqueCount, totalNonMissing) = CountDistinct(values);
        var uniqueRatio = totalNonMissing == 0 ? 0 : uniqueCount / (double)totalNonMissing;
        var role = ClassifyRole(columnName, dataType, uniqueCount, uniqueRatio);

        return new ColumnTypeInference(dataType, role, uniqueCount, uniqueRatio);
    }

    private static ColumnDataType ClassifyDataType(
        int nonMissing,
        int numeric,
        int integral,
        int date,
        int boolean)
    {
        var threshold = nonMissing * TypeAcceptanceThreshold;

        // Booleans first: their textual spellings never parse as numbers or dates, so there is no
        // competition, and checking them first keeps flag columns out of the text bucket.
        if (boolean >= threshold)
        {
            return ColumnDataType.Boolean;
        }

        if (numeric >= threshold)
        {
            return integral >= numeric ? ColumnDataType.Integer : ColumnDataType.Decimal;
        }

        if (date >= threshold)
        {
            return ColumnDataType.DateTime;
        }

        return ColumnDataType.Text;
    }

    private ColumnRole ClassifyRole(
        string columnName,
        ColumnDataType dataType,
        int uniqueCount,
        double uniqueRatio)
    {
        switch (dataType)
        {
            case ColumnDataType.Empty:
                return ColumnRole.Empty;

            case ColumnDataType.Boolean:
                return ColumnRole.Boolean;

            case ColumnDataType.DateTime:
                return ColumnRole.Temporal;

            case ColumnDataType.Integer:
            case ColumnDataType.Decimal:
                // A numeric column is only demoted to an identifier when its values are essentially
                // unique *and* its name says so. Without the name check, a revenue column with no
                // repeated values would stop being aggregatable, which is a much worse error.
                return uniqueRatio >= _options.IdentifierUniqueRatio && LooksLikeIdentifierName(columnName)
                    ? ColumnRole.Identifier
                    : ColumnRole.Numeric;

            default:
                if (uniqueCount <= 1)
                {
                    return ColumnRole.Categorical;
                }

                if (uniqueRatio >= _options.IdentifierUniqueRatio)
                {
                    return ColumnRole.Identifier;
                }

                return uniqueCount <= _options.MaxCategoricalUniqueValues
                    ? ColumnRole.Categorical
                    : ColumnRole.FreeText;
        }
    }

    private static bool LooksLikeIdentifierName(string columnName)
    {
        var normalised = SqlIdentifier.Sanitise(columnName, 0);

        return normalised is "id" or "uuid" or "guid" or "key"
               || normalised.EndsWith("_id", StringComparison.Ordinal)
               || normalised.EndsWith("_no", StringComparison.Ordinal)
               || normalised.EndsWith("_code", StringComparison.Ordinal)
               || normalised.EndsWith("_number", StringComparison.Ordinal)
               || normalised.EndsWith("id", StringComparison.Ordinal) && normalised.Length <= 12;
    }

    private (int UniqueCount, int NonMissing) CountDistinct(IReadOnlyList<string?> values)
    {
        var distinct = new HashSet<string>(StringComparer.Ordinal);
        var nonMissing = 0;

        foreach (var value in values)
        {
            if (_missingValues.IsMissing(value))
            {
                continue;
            }

            nonMissing++;
            distinct.Add(value!.Trim());
        }

        return (distinct.Count, nonMissing);
    }

    /// <summary>
    /// Samples evenly across the column instead of taking a prefix. Files are frequently sorted, so
    /// the first thousand rows are often the least representative thousand rows in the file.
    /// </summary>
    private static IReadOnlyList<string?> TakeStridedSample(IReadOnlyList<string?> values, int maxSamples)
    {
        if (values.Count <= maxSamples)
        {
            return values;
        }

        var stride = (int)Math.Ceiling(values.Count / (double)maxSamples);
        var sample = new List<string?>(maxSamples);

        for (var i = 0; i < values.Count && sample.Count < maxSamples; i += stride)
        {
            sample.Add(values[i]);
        }

        return sample;
    }
}

/// <summary>The outcome of inferring a column type.</summary>
public sealed record ColumnTypeInference(
    ColumnDataType DataType,
    ColumnRole Role,
    int UniqueCount,
    double UniqueRatio);
