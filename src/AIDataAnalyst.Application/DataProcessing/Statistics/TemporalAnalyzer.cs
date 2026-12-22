using System.Globalization;
using AIDataAnalyst.Application.Models.Statistics;

namespace AIDataAnalyst.Application.DataProcessing.Statistics;

/// <summary>Summarises a date column and buckets it into a timeline for trend charts.</summary>
public static class TemporalAnalyzer
{
    /// <summary>Above this many buckets the granularity is coarsened, to keep a line chart readable.</summary>
    private const int MaxBuckets = 60;

    public static TemporalStatistics Analyse(IReadOnlyList<DateTime> values)
    {
        if (values.Count == 0)
        {
            return new TemporalStatistics();
        }

        var min = values[0];
        var max = values[0];
        var distinctDays = new HashSet<DateTime>();

        foreach (var value in values)
        {
            if (value < min)
            {
                min = value;
            }

            if (value > max)
            {
                max = value;
            }

            distinctDays.Add(value.Date);
        }

        var spanDays = (max - min).TotalDays;
        var granularity = ChooseGranularity(spanDays);

        return new TemporalStatistics
        {
            Min = min,
            Max = max,
            DistinctDays = distinctDays.Count,
            SpanDays = Math.Round(spanDays, 2),
            Granularity = granularity,
            Timeline = BuildTimeline(values, granularity)
        };
    }

    /// <summary>
    /// Picks the bucket size that keeps the number of points readable. Two years of daily data
    /// plotted per day is 730 unlabelled ticks; plotted per month it is a trend.
    /// </summary>
    public static string ChooseGranularity(double spanDays) => spanDays switch
    {
        <= MaxBuckets => "day",
        <= MaxBuckets * 7 => "week",
        <= MaxBuckets * 31 => "month",
        <= MaxBuckets * 92 => "quarter",
        _ => "year"
    };

    public static IReadOnlyList<TemporalBucket> BuildTimeline(
        IReadOnlyList<DateTime> values,
        string granularity)
    {
        if (values.Count == 0)
        {
            return Array.Empty<TemporalBucket>();
        }

        var buckets = new Dictionary<DateTime, int>();

        foreach (var value in values)
        {
            var key = TruncateTo(value, granularity);
            buckets[key] = buckets.GetValueOrDefault(key) + 1;
        }

        return buckets
            .OrderBy(kvp => kvp.Key)
            .Select(kvp => new TemporalBucket
            {
                Start = kvp.Key,
                Count = kvp.Value,
                Label = FormatBucket(kvp.Key, granularity)
            })
            .ToArray();
    }

    /// <summary>Rounds a timestamp down to the start of its bucket.</summary>
    public static DateTime TruncateTo(DateTime value, string granularity) => granularity switch
    {
        "week" => value.Date.AddDays(-(int)value.DayOfWeek),
        "month" => new DateTime(value.Year, value.Month, 1, 0, 0, 0, value.Kind),
        "quarter" => new DateTime(value.Year, (value.Month - 1) / 3 * 3 + 1, 1, 0, 0, 0, value.Kind),
        "year" => new DateTime(value.Year, 1, 1, 0, 0, 0, value.Kind),
        _ => value.Date
    };

    public static string FormatBucket(DateTime start, string granularity) => granularity switch
    {
        "week" => start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        "month" => start.ToString("yyyy-MM", CultureInfo.InvariantCulture),
        "quarter" => FormattableString.Invariant($"{start.Year} Q{(start.Month - 1) / 3 + 1}"),
        "year" => start.ToString("yyyy", CultureInfo.InvariantCulture),
        _ => start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    };

    /// <summary>
    /// Describes the direction of a series by comparing the mean of its first third with the mean
    /// of its last third.
    /// </summary>
    /// <remarks>
    /// Deliberately crude, and labelled as such wherever it is shown. Comparing the ends of a
    /// series is enough to say "revenue is higher at the end of this period than the start"; it is
    /// not a trend test, and the wording never implies one.
    /// </remarks>
    public static string DescribeDirection(IReadOnlyList<double> series, double relativeTolerance = 0.05)
    {
        if (series.Count < 4)
        {
            return "unclear";
        }

        var third = Math.Max(1, series.Count / 3);
        var head = series.Take(third).Average();
        var tail = series.Skip(series.Count - third).Average();

        if (Math.Abs(head) < double.Epsilon)
        {
            return Math.Abs(tail) < double.Epsilon ? "stable" : "increasing";
        }

        var change = (tail - head) / Math.Abs(head);

        return change switch
        {
            _ when change > relativeTolerance => "increasing",
            _ when change < -relativeTolerance => "decreasing",
            _ => "stable"
        };
    }
}
