using AIDataAnalyst.Application.Models.Profiling;
using AIDataAnalyst.Application.Models.Statistics;

namespace AIDataAnalyst.Application.DataProcessing.Statistics;

/// <summary>
/// Flags unusual values in a numeric column using two independent methods.
/// </summary>
/// <remarks>
/// Both methods are reported because neither is right on its own. The z-score test assumes roughly
/// normal data and computes its threshold from a mean and standard deviation that the outliers
/// themselves inflate, so a few extreme points can mask each other. Tukey fences from the
/// interquartile range are robust to that, but flag a long tail of points in genuinely skewed data
/// such as revenue. Showing both, with the fences, lets the user decide which story fits their
/// column rather than being handed a single opaque verdict.
/// </remarks>
public static class OutlierDetector
{
    /// <summary>
    /// Detects outliers in a column.
    /// </summary>
    /// <param name="values">Non-missing numeric values.</param>
    /// <param name="iqrMultiplier">Fence width in interquartile ranges. Tukey's original value is 1.5.</param>
    /// <param name="zScoreThreshold">Absolute z-score at or above which a value is flagged.</param>
    /// <param name="maxExamples">How many example values to keep for display.</param>
    public static OutlierSummary Detect(
        string columnName,
        IReadOnlyList<double> values,
        double iqrMultiplier = 1.5,
        double zScoreThreshold = 3.0,
        int maxExamples = 10)
    {
        if (values.Count == 0)
        {
            return new OutlierSummary { ColumnName = columnName, ZScoreThreshold = zScoreThreshold };
        }

        var sorted = values.ToArray();
        Array.Sort(sorted);

        var q1 = DescriptiveStatisticsCalculator.PercentileFromSorted(sorted, 0.25);
        var q3 = DescriptiveStatisticsCalculator.PercentileFromSorted(sorted, 0.75);
        var iqr = q3 - q1;
        var lowerFence = q1 - iqrMultiplier * iqr;
        var upperFence = q3 + iqrMultiplier * iqr;

        var mean = sorted.Average();
        var standardDeviation = Math.Sqrt(DescriptiveStatisticsCalculator.Variance(sorted, mean));

        var iqrOutliers = 0;
        var zScoreOutliers = 0;

        // Ranked by distance from the mean so the examples shown are the most striking ones.
        var examples = new List<(double Value, double Distance)>();

        foreach (var value in sorted)
        {
            // With a zero IQR both fences sit on the same point, and Tukey's rule would flag every
            // value that differs from the dominant one — every non-zero entry of a mostly-zero
            // column. The method is not meaningful there, so it is skipped and the z-score test
            // carries the column alone.
            var isIqrOutlier = iqr > double.Epsilon && (value < lowerFence || value > upperFence);
            var isZScoreOutlier = standardDeviation > double.Epsilon
                                  && Math.Abs((value - mean) / standardDeviation) >= zScoreThreshold;

            if (isIqrOutlier)
            {
                iqrOutliers++;
            }

            if (isZScoreOutlier)
            {
                zScoreOutliers++;
            }

            if (isIqrOutlier || isZScoreOutlier)
            {
                examples.Add((value, Math.Abs(value - mean)));
            }
        }

        var exampleValues = examples
            .OrderByDescending(e => e.Distance)
            .Take(maxExamples)
            .Select(e => e.Value)
            .ToArray();

        return new OutlierSummary
        {
            ColumnName = columnName,
            EvaluatedCount = sorted.Length,
            LowerFence = lowerFence,
            UpperFence = upperFence,
            IqrOutlierCount = iqrOutliers,
            IqrOutlierPercentage = Percentage(iqrOutliers, sorted.Length),
            ZScoreThreshold = zScoreThreshold,
            ZScoreOutlierCount = zScoreOutliers,
            ZScoreOutlierPercentage = Percentage(zScoreOutliers, sorted.Length),
            ExampleValues = exampleValues
        };
    }

    /// <summary>
    /// Builds the five-number summary for a box plot: whiskers reach the most extreme values still
    /// inside the fences, and everything beyond becomes a plotted outlier point.
    /// </summary>
    public static BoxPlotFiveNumber BuildFiveNumberSummary(
        IReadOnlyList<double> values,
        double iqrMultiplier = 1.5,
        int maxOutlierPoints = 30)
    {
        if (values.Count == 0)
        {
            return new BoxPlotFiveNumber(0, 0, 0, 0, 0, Array.Empty<double>(), 0);
        }

        var sorted = values.ToArray();
        Array.Sort(sorted);

        var q1 = DescriptiveStatisticsCalculator.PercentileFromSorted(sorted, 0.25);
        var median = DescriptiveStatisticsCalculator.PercentileFromSorted(sorted, 0.5);
        var q3 = DescriptiveStatisticsCalculator.PercentileFromSorted(sorted, 0.75);
        var iqr = q3 - q1;
        var lowerFence = q1 - iqrMultiplier * iqr;
        var upperFence = q3 + iqrMultiplier * iqr;

        var whiskerLow = sorted[0];
        var whiskerHigh = sorted[^1];
        var outliers = new List<double>();

        if (iqr > double.Epsilon)
        {
            whiskerLow = sorted.FirstOrDefault(v => v >= lowerFence, sorted[0]);
            whiskerHigh = sorted.LastOrDefault(v => v <= upperFence, sorted[^1]);

            outliers.AddRange(sorted.Where(v => v < lowerFence || v > upperFence));
        }

        var sampledOutliers = outliers.Count <= maxOutlierPoints
            ? outliers
            : outliers.OrderByDescending(v => Math.Abs(v - median)).Take(maxOutlierPoints).ToList();

        return new BoxPlotFiveNumber(
            whiskerLow,
            q1,
            median,
            q3,
            whiskerHigh,
            sampledOutliers,
            sorted.Length);
    }

    private static double Percentage(int count, int total) =>
        total == 0 ? 0 : Math.Round(count * 100d / total, 2);
}

/// <summary>The values a box plot needs, with whiskers already clamped to the fences.</summary>
public sealed record BoxPlotFiveNumber(
    double Minimum,
    double Q1,
    double Median,
    double Q3,
    double Maximum,
    IReadOnlyList<double> Outliers,
    int Count);
