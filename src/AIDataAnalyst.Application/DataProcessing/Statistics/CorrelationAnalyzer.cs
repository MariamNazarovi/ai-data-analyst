using AIDataAnalyst.Application.Models.Profiling;

namespace AIDataAnalyst.Application.DataProcessing.Statistics;

/// <summary>
/// Computes Pearson correlations between numeric columns.
/// </summary>
/// <remarks>
/// Pairs are compared on rows where both values are present, rather than dropping any row with a
/// missing value anywhere. Listwise deletion on a wide dataset with scattered gaps can throw away
/// most of the data and produce a correlation computed from a handful of rows — so the sample size
/// behind each coefficient is reported alongside it, and pairs with too little overlap are
/// excluded rather than shown as if they meant something.
/// </remarks>
public static class CorrelationAnalyzer
{
    /// <summary>Below this many overlapping observations a coefficient is not reported at all.</summary>
    public const int MinimumSampleSize = 3;

    /// <summary>Pairs at or above this absolute coefficient are surfaced as notable.</summary>
    public const double NotableThreshold = 0.5d;

    /// <summary>
    /// Builds the full matrix plus the strongest pairs.
    /// </summary>
    /// <param name="columns">
    /// Numeric columns as parallel arrays of nullable values, indexed by row. <c>null</c> marks a
    /// missing or unparseable value.
    /// </param>
    public static CorrelationMatrix Analyse(IReadOnlyList<NumericColumnValues> columns, int topCount = 5)
    {
        if (columns.Count < 2)
        {
            return CorrelationMatrix.Empty();
        }

        var names = columns.Select(c => c.Name).ToArray();
        var size = columns.Count;
        var matrix = new double[size][];
        var pairs = new List<CorrelationPair>();

        for (var i = 0; i < size; i++)
        {
            matrix[i] = new double[size];
            matrix[i][i] = 1d;
        }

        for (var i = 0; i < size; i++)
        {
            for (var j = i + 1; j < size; j++)
            {
                var (coefficient, sampleSize) = Pearson(columns[i].Values, columns[j].Values);

                matrix[i][j] = coefficient;
                matrix[j][i] = coefficient;

                if (sampleSize >= MinimumSampleSize && !double.IsNaN(coefficient))
                {
                    pairs.Add(new CorrelationPair
                    {
                        ColumnA = names[i],
                        ColumnB = names[j],
                        Coefficient = Math.Round(coefficient, 4),
                        SampleSize = sampleSize,
                        Strength = DescribeStrength(coefficient)
                    });
                }
            }
        }

        var ordered = pairs.OrderByDescending(p => Math.Abs(p.Coefficient)).ToArray();

        return new CorrelationMatrix
        {
            Columns = names,
            Values = matrix.Select(row => (IReadOnlyList<double>)row.Select(v => Math.Round(v, 4)).ToArray()).ToArray(),
            AllPairs = ordered,
            StrongestPositive = ordered.Where(p => p.Coefficient > 0)
                                       .OrderByDescending(p => p.Coefficient)
                                       .Take(topCount)
                                       .ToArray(),
            StrongestNegative = ordered.Where(p => p.Coefficient < 0)
                                       .OrderBy(p => p.Coefficient)
                                       .Take(topCount)
                                       .ToArray()
        };
    }

    /// <summary>
    /// Pearson product-moment correlation over rows where both values are present.
    /// </summary>
    /// <returns>
    /// The coefficient and the number of overlapping observations. Returns <c>0</c> when either
    /// column is constant over the overlap, because a correlation is undefined there rather than
    /// zero — the sample size lets the caller tell the two cases apart.
    /// </returns>
    public static (double Coefficient, int SampleSize) Pearson(
        IReadOnlyList<double?> left,
        IReadOnlyList<double?> right)
    {
        var length = Math.Min(left.Count, right.Count);

        var n = 0;
        double sumX = 0, sumY = 0, sumXy = 0, sumX2 = 0, sumY2 = 0;

        for (var i = 0; i < length; i++)
        {
            var x = left[i];
            var y = right[i];

            if (x is null || y is null)
            {
                continue;
            }

            n++;
            sumX += x.Value;
            sumY += y.Value;
            sumXy += x.Value * y.Value;
            sumX2 += x.Value * x.Value;
            sumY2 += y.Value * y.Value;
        }

        if (n < MinimumSampleSize)
        {
            return (0d, n);
        }

        var numerator = n * sumXy - sumX * sumY;
        var denominator = Math.Sqrt((n * sumX2 - sumX * sumX) * (n * sumY2 - sumY * sumY));

        if (denominator < double.Epsilon)
        {
            return (0d, n);
        }

        var coefficient = numerator / denominator;

        // Floating-point error can push a perfect correlation a hair outside the valid range.
        return (Math.Clamp(coefficient, -1d, 1d), n);
    }

    /// <summary>Conventional verbal labels for coefficient magnitude.</summary>
    public static string DescribeStrength(double coefficient)
    {
        var magnitude = Math.Abs(coefficient);

        return magnitude switch
        {
            >= 0.8 => "very strong",
            >= 0.6 => "strong",
            >= 0.4 => "moderate",
            >= 0.2 => "weak",
            _ => "negligible"
        };
    }

    /// <summary>
    /// The caveat returned with every correlation response. Kept as a constant so the API, the
    /// report and the model prompt all say the same thing.
    /// </summary>
    public const string Caveat =
        "Correlation measures linear association only, and association is not causation. " +
        "A strong coefficient can come from a shared cause, a confounding variable, or two columns " +
        "derived from each other. Investigate before acting on any relationship shown here.";
}

/// <summary>A numeric column prepared for correlation: values by row, with gaps as <c>null</c>.</summary>
public sealed record NumericColumnValues(string Name, IReadOnlyList<double?> Values);
