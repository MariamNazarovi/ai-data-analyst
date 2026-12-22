using AIDataAnalyst.Application.DataProcessing.Statistics;
using Shouldly;

namespace AIDataAnalyst.UnitTests.DataProcessing;

/// <summary>
/// Checks the statistics against values worked out by hand.
/// </summary>
/// <remarks>
/// Expected values here come from the standard definitions — the sample standard deviation and the
/// linear-interpolation quantile that Excel, NumPy and R agree on by default — rather than from
/// running the code and recording what it produced. A test written the other way round only proves
/// the code is consistent with itself.
/// </remarks>
public class DescriptiveStatisticsCalculatorTests
{
    [Fact]
    public void Calculate_ProducesCorrectSummaryForKnownData()
    {
        var values = new double[] { 2, 4, 4, 4, 5, 5, 7, 9 };

        var stats = DescriptiveStatisticsCalculator.Calculate(values);

        stats.Count.ShouldBe(8);
        stats.Min.ShouldBe(2);
        stats.Max.ShouldBe(9);
        stats.Sum.ShouldBe(40);
        stats.Mean.ShouldBe(5);
        stats.Median.ShouldBe(4.5);

        // Sample standard deviation: sum of squared deviations is 32, divided by n-1 = 7.
        stats.Variance.ShouldBe(32d / 7, 0.0001);
        stats.StandardDeviation.ShouldBe(Math.Sqrt(32d / 7), 0.0001);
    }

    [Fact]
    public void Median_AveragesTheMiddlePairForAnEvenCount()
    {
        DescriptiveStatisticsCalculator.Median(new double[] { 1, 2, 3, 4 }).ShouldBe(2.5);
    }

    [Fact]
    public void Median_ReturnsTheMiddleValueForAnOddCount()
    {
        DescriptiveStatisticsCalculator.Median(new double[] { 1, 2, 3, 4, 5 }).ShouldBe(3);
    }

    // For 1..10 the position of percentile p is 9p. p = 0.25 lands at 2.25, a quarter of the way
    // from the third value (3) to the fourth (4), giving 3.25.
    [Theory]
    [InlineData(0.0, 1)]
    [InlineData(0.25, 3.25)]
    [InlineData(0.5, 5.5)]
    [InlineData(0.75, 7.75)]
    [InlineData(1.0, 10)]
    public void Percentile_InterpolatesBetweenOrderStatistics(double percentile, double expected)
    {
        var values = Enumerable.Range(1, 10).Select(i => (double)i).ToArray();

        DescriptiveStatisticsCalculator.Percentile(values, percentile).ShouldBe(expected, 0.0001);
    }

    [Fact]
    public void Percentile_HandlesASingleValue()
    {
        DescriptiveStatisticsCalculator.Percentile(new[] { 42d }, 0.75).ShouldBe(42);
    }

    [Fact]
    public void Calculate_ReturnsZeroStandardDeviationForASingleValue()
    {
        // With one observation the sample estimator is undefined; returning zero rather than
        // dividing by zero keeps the whole profile finite.
        var stats = DescriptiveStatisticsCalculator.Calculate(new[] { 7d });

        stats.StandardDeviation.ShouldBe(0);
        stats.Variance.ShouldBe(0);
        stats.Mean.ShouldBe(7);
    }

    [Fact]
    public void Calculate_ReturnsAnEmptyResultForNoValues()
    {
        var stats = DescriptiveStatisticsCalculator.Calculate(Array.Empty<double>());

        stats.Count.ShouldBe(0);
        stats.Histogram.ShouldBeEmpty();
    }

    [Fact]
    public void Skewness_IsPositiveForARightTailedDistribution()
    {
        var values = new double[] { 1, 1, 1, 2, 2, 3, 4, 5, 10, 50 };
        var mean = values.Average();
        var standardDeviation = Math.Sqrt(DescriptiveStatisticsCalculator.Variance(values, mean));

        DescriptiveStatisticsCalculator.Skewness(values, mean, standardDeviation).ShouldBeGreaterThan(1);
    }

    [Fact]
    public void Skewness_IsNearZeroForASymmetricDistribution()
    {
        var values = new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 };
        var mean = values.Average();
        var standardDeviation = Math.Sqrt(DescriptiveStatisticsCalculator.Variance(values, mean));

        DescriptiveStatisticsCalculator.Skewness(values, mean, standardDeviation)
            .ShouldBe(0, 0.0001);
    }

    [Fact]
    public void Skewness_IsZeroWhenEveryValueIsIdentical()
    {
        var values = new double[] { 5, 5, 5, 5 };

        DescriptiveStatisticsCalculator.Skewness(values, 5, 0).ShouldBe(0);
    }

    [Fact]
    public void BuildHistogram_CountsEveryValueExactlyOnce()
    {
        var sorted = Enumerable.Range(1, 100).Select(i => (double)i).ToArray();

        var histogram = DescriptiveStatisticsCalculator.BuildHistogram(sorted, 10);

        histogram.Count.ShouldBe(10);

        // The maximum sits exactly on the last upper edge; if it were dropped or double-counted the
        // total would not match.
        histogram.Sum(b => b.Count).ShouldBe(100);
    }

    [Fact]
    public void BuildHistogram_ProducesASingleBinForAConstantColumn()
    {
        var sorted = new double[] { 5, 5, 5, 5 };

        var histogram = DescriptiveStatisticsCalculator.BuildHistogram(sorted, 20);

        histogram.Count.ShouldBe(1);
        histogram[0].Count.ShouldBe(4);
    }

    [Fact]
    public void Calculate_DoesNotMutateTheCallersArray()
    {
        var values = new double[] { 5, 3, 1, 4, 2 };
        var original = values.ToArray();

        DescriptiveStatisticsCalculator.Calculate(values);

        values.ShouldBe(original);
    }
}
