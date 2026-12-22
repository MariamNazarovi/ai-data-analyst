using System.Globalization;
using AIDataAnalyst.Application.Models.Statistics;

namespace AIDataAnalyst.Application.DataProcessing.Statistics;

/// <summary>
/// Computes the descriptive statistics for a numeric column.
/// </summary>
/// <remarks>
/// Written out rather than pulled from a statistics package so the definitions are explicit and
/// testable: the standard deviation is the sample estimator, quantiles use linear interpolation
/// between order statistics (the definition Excel, NumPy and R agree on by default), and skewness
/// is the adjusted Fisher-Pearson coefficient. Getting a median subtly wrong is the kind of bug
/// that never surfaces as an error, only as a number someone eventually disputes.
/// </remarks>
public static class DescriptiveStatisticsCalculator
{
    /// <summary>
    /// Computes statistics from unsorted values. Values are copied before sorting so the caller's
    /// array is left alone.
    /// </summary>
    public static NumericStatistics Calculate(IReadOnlyList<double> values, int histogramBins = 20)
    {
        if (values.Count == 0)
        {
            return new NumericStatistics();
        }

        var sorted = values.ToArray();
        Array.Sort(sorted);

        return CalculateFromSorted(sorted, histogramBins);
    }

    /// <summary>Computes statistics from an already-sorted array, avoiding a redundant sort.</summary>
    public static NumericStatistics CalculateFromSorted(double[] sorted, int histogramBins = 20)
    {
        if (sorted.Length == 0)
        {
            return new NumericStatistics();
        }

        var count = sorted.Length;
        var sum = 0d;

        foreach (var value in sorted)
        {
            sum += value;
        }

        var mean = sum / count;
        var variance = Variance(sorted, mean);
        var standardDeviation = Math.Sqrt(variance);

        return new NumericStatistics
        {
            Count = count,
            Min = sorted[0],
            Max = sorted[^1],
            Sum = sum,
            Mean = mean,
            Median = PercentileFromSorted(sorted, 0.5),
            Q1 = PercentileFromSorted(sorted, 0.25),
            Q3 = PercentileFromSorted(sorted, 0.75),
            Variance = variance,
            StandardDeviation = standardDeviation,
            Skewness = Skewness(sorted, mean, standardDeviation),
            Histogram = BuildHistogram(sorted, histogramBins)
        };
    }

    /// <summary>Sample variance, using the n-1 denominator. Zero for fewer than two values.</summary>
    public static double Variance(IReadOnlyList<double> values, double mean)
    {
        if (values.Count < 2)
        {
            return 0d;
        }

        var sumOfSquares = 0d;

        foreach (var value in values)
        {
            var deviation = value - mean;
            sumOfSquares += deviation * deviation;
        }

        return sumOfSquares / (values.Count - 1);
    }

    /// <summary>
    /// Percentile of a sorted array using linear interpolation between the two nearest ranks.
    /// </summary>
    /// <param name="percentile">A proportion in the range 0..1.</param>
    public static double PercentileFromSorted(double[] sorted, double percentile)
    {
        if (sorted.Length == 0)
        {
            return 0d;
        }

        if (sorted.Length == 1)
        {
            return sorted[0];
        }

        var clamped = Math.Clamp(percentile, 0d, 1d);
        var position = (sorted.Length - 1) * clamped;
        var lowerIndex = (int)Math.Floor(position);
        var upperIndex = (int)Math.Ceiling(position);

        if (lowerIndex == upperIndex)
        {
            return sorted[lowerIndex];
        }

        var fraction = position - lowerIndex;
        return sorted[lowerIndex] + (sorted[upperIndex] - sorted[lowerIndex]) * fraction;
    }

    public static double Percentile(IReadOnlyList<double> values, double percentile)
    {
        var sorted = values.ToArray();
        Array.Sort(sorted);
        return PercentileFromSorted(sorted, percentile);
    }

    public static double Median(IReadOnlyList<double> values) => Percentile(values, 0.5);

    /// <summary>
    /// Adjusted Fisher-Pearson standardised moment coefficient. Returns zero when the sample is too
    /// small for the estimator to be defined, or when every value is identical.
    /// </summary>
    public static double Skewness(IReadOnlyList<double> values, double mean, double standardDeviation)
    {
        var n = values.Count;

        if (n < 3 || standardDeviation < double.Epsilon)
        {
            return 0d;
        }

        var sumOfCubes = 0d;

        foreach (var value in values)
        {
            var z = (value - mean) / standardDeviation;
            sumOfCubes += z * z * z;
        }

        return n / ((double)(n - 1) * (n - 2)) * sumOfCubes;
    }

    /// <summary>
    /// Builds equal-width bins across the observed range. A column where every value is identical
    /// gets a single bin rather than a division by zero.
    /// </summary>
    public static IReadOnlyList<HistogramBin> BuildHistogram(double[] sorted, int binCount)
    {
        if (sorted.Length == 0 || binCount <= 0)
        {
            return Array.Empty<HistogramBin>();
        }

        var min = sorted[0];
        var max = sorted[^1];

        if (Math.Abs(max - min) < double.Epsilon)
        {
            return new[]
            {
                new HistogramBin
                {
                    LowerBound = min,
                    UpperBound = max,
                    Count = sorted.Length,
                    Label = FormatBound(min)
                }
            };
        }

        var bins = Math.Min(binCount, Math.Max(1, sorted.Length));
        var width = (max - min) / bins;
        var counts = new int[bins];

        foreach (var value in sorted)
        {
            var index = (int)((value - min) / width);

            // The maximum lands exactly on the upper edge; keep it in the last bin.
            if (index >= bins)
            {
                index = bins - 1;
            }

            counts[index]++;
        }

        var result = new HistogramBin[bins];

        for (var i = 0; i < bins; i++)
        {
            var lower = min + width * i;
            var upper = i == bins - 1 ? max : lower + width;

            result[i] = new HistogramBin
            {
                LowerBound = lower,
                UpperBound = upper,
                Count = counts[i],
                Label = $"{FormatBound(lower)} – {FormatBound(upper)}"
            };
        }

        return result;
    }

    private static string FormatBound(double value)
    {
        var magnitude = Math.Abs(value);

        var format = magnitude switch
        {
            0 => "0",
            >= 1_000_000 => "0.##e+0",
            >= 100 => "0",
            >= 1 => "0.##",
            _ => "0.####"
        };

        return value.ToString(format, CultureInfo.InvariantCulture);
    }
}
