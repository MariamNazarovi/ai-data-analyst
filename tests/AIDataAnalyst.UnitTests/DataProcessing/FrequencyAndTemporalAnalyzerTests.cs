using AIDataAnalyst.Application.DataProcessing.Statistics;
using Shouldly;

namespace AIDataAnalyst.UnitTests.DataProcessing;

public class FrequencyAnalyzerTests
{
    [Fact]
    public void Analyse_RanksValuesByFrequency()
    {
        var values = new[] { "a", "b", "a", "c", "a", "b" };

        var result = FrequencyAnalyzer.Analyse(values);

        result.UniqueCount.ShouldBe(3);
        result.Mode.ShouldBe("a");
        result.ModeCount.ShouldBe(3);
        result.TopValues.Select(v => v.Value).ShouldBe(new[] { "a", "b", "c" });
        result.TopValues[0].Percentage.ShouldBe(50);
    }

    [Fact]
    public void Analyse_CapsTheTopValues()
    {
        var values = Enumerable.Range(0, 100).Select(i => $"v{i}").ToArray();

        FrequencyAnalyzer.Analyse(values, topCount: 5).TopValues.Count.ShouldBe(5);
    }

    [Fact]
    public void NormalisedEntropy_IsOneForAnEvenSplit()
    {
        FrequencyAnalyzer.NormalisedEntropy(new[] { 25, 25, 25, 25 }, 100).ShouldBe(1, 0.0001);
    }

    [Fact]
    public void NormalisedEntropy_IsLowWhenOneValueDominates()
    {
        FrequencyAnalyzer.NormalisedEntropy(new[] { 97, 1, 1, 1 }, 100).ShouldBeLessThan(0.2);
    }

    [Fact]
    public void NormalisedEntropy_IsZeroForASingleCategory()
    {
        FrequencyAnalyzer.NormalisedEntropy(new[] { 50 }, 50).ShouldBe(0);
    }

    [Fact]
    public void FindInconsistentVariants_GroupsValuesDifferingOnlyByCaseAndSpacing()
    {
        var distinct = new[] { "North", "north", "NORTH", "North ", "South", "Low-Cost", "low cost" };

        var groups = FrequencyAnalyzer.FindInconsistentVariants(distinct);

        groups.Count.ShouldBe(2);
        groups[0].Count.ShouldBe(4);
        groups.ShouldNotContain(g => g.Contains("South"));
    }

    [Fact]
    public void FindInconsistentVariants_ReturnsNothingForCleanCategories()
    {
        FrequencyAnalyzer.FindInconsistentVariants(new[] { "North", "South", "East" }).ShouldBeEmpty();
    }
}

public class TemporalAnalyzerTests
{
    [Theory]
    [InlineData(30, "day")]
    [InlineData(200, "week")]
    [InlineData(730, "month")]
    [InlineData(4000, "quarter")]
    [InlineData(20000, "year")]
    public void ChooseGranularity_KeepsTheTimelineReadable(double spanDays, string expected)
    {
        TemporalAnalyzer.ChooseGranularity(spanDays).ShouldBe(expected);
    }

    [Fact]
    public void Analyse_ReportsTheRangeAndBucketsTwoYearsByMonth()
    {
        // Two years of daily data is 730 points — unreadable as a line. Monthly buckets give 24.
        var start = new DateTime(2023, 1, 1);
        var dates = Enumerable.Range(0, 730).Select(d => start.AddDays(d)).ToArray();

        var result = TemporalAnalyzer.Analyse(dates);

        result.Min.ShouldBe(start);
        result.Max.ShouldBe(new DateTime(2024, 12, 30));
        result.DistinctDays.ShouldBe(730);
        result.Granularity.ShouldBe("month");
        result.Timeline.Count.ShouldBe(24);
        result.Timeline.Sum(b => b.Count).ShouldBe(730);
        result.Timeline[0].Label.ShouldBe("2023-01");
    }

    [Fact]
    public void Analyse_BucketsASingleYearByWeek()
    {
        var start = new DateTime(2024, 1, 1);
        var dates = Enumerable.Range(0, 365).Select(d => start.AddDays(d)).ToArray();

        var result = TemporalAnalyzer.Analyse(dates);

        result.Granularity.ShouldBe("week");
        result.Timeline.Count.ShouldBeLessThanOrEqualTo(60);
    }

    [Theory]
    [InlineData("month", 2024, 5, 1)]
    [InlineData("quarter", 2024, 4, 1)]
    [InlineData("year", 2024, 1, 1)]
    public void TruncateTo_RoundsDownToTheStartOfTheBucket(string granularity, int year, int month, int day)
    {
        TemporalAnalyzer.TruncateTo(new DateTime(2024, 5, 17), granularity)
            .ShouldBe(new DateTime(year, month, day));
    }

    [Fact]
    public void FormatBucket_LabelsQuarters()
    {
        TemporalAnalyzer.FormatBucket(new DateTime(2024, 7, 1), "quarter").ShouldBe("2024 Q3");
    }

    [Theory]
    [InlineData(new double[] { 10, 11, 12, 20, 25, 30 }, "increasing")]
    [InlineData(new double[] { 30, 28, 25, 12, 10, 8 }, "decreasing")]
    [InlineData(new double[] { 10, 10, 11, 10, 10, 10 }, "stable")]
    [InlineData(new double[] { 1, 2 }, "unclear")]
    public void DescribeDirection_ComparesTheEndsOfTheSeries(double[] series, string expected)
    {
        TemporalAnalyzer.DescribeDirection(series).ShouldBe(expected);
    }
}
