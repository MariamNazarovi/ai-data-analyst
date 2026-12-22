using AIDataAnalyst.Application.DataProcessing.Statistics;
using Shouldly;

namespace AIDataAnalyst.UnitTests.DataProcessing;

public class OutlierDetectorTests
{
    [Fact]
    public void Detect_FindsAValueOutsideTheInterquartileFences()
    {
        // 1..10 plus 100. Q1 = 3, Q3 = 8.5 on the eleven values, so the upper fence sits well below
        // 100 whichever way the quartiles round.
        var values = new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 100 };

        var result = OutlierDetector.Detect("value", values);

        result.IqrOutlierCount.ShouldBe(1);
        result.ExampleValues.ShouldContain(100);
        result.UpperFence.ShouldBeLessThan(100);
        result.HasOutliers.ShouldBeTrue();
    }

    [Fact]
    public void Detect_FindsNothingInAUniformSpread()
    {
        var values = Enumerable.Range(1, 100).Select(i => (double)i).ToArray();

        var result = OutlierDetector.Detect("value", values);

        result.IqrOutlierCount.ShouldBe(0);
        result.ZScoreOutlierCount.ShouldBe(0);
        result.HasOutliers.ShouldBeFalse();
    }

    [Fact]
    public void Detect_ReportsBothMethodsSeparately()
    {
        // 1..10 plus 30. The fences are [-4, 16], so the IQR method flags 30. But 30 also inflates
        // the standard deviation it is measured against, pulling its own z-score down to about 2.8 —
        // under the threshold of 3. Reporting both is the point: they genuinely disagree, and the
        // disagreement tells the reader something about the column.
        var values = new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 30 };

        var result = OutlierDetector.Detect("value", values);

        result.IqrOutlierCount.ShouldBe(1);
        result.ZScoreOutlierCount.ShouldBe(0);
    }

    [Fact]
    public void Detect_SkipsTheIqrMethodWhenTheInterquartileRangeIsZero()
    {
        // With most values identical, Q1 equals Q3 and both fences collapse onto one point. Tukey's
        // rule would then flag every value that differs at all — in a zero-inflated column, every
        // non-zero entry. The IQR method is not meaningful there, so it reports nothing and the
        // z-score test carries the column.
        var values = new double[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 5, 7 };

        var result = OutlierDetector.Detect("value", values);

        result.IqrOutlierCount.ShouldBe(0);
    }

    [Fact]
    public void Detect_FlagsBothTails()
    {
        var values = new double[] { -100, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 100 };

        var result = OutlierDetector.Detect("value", values);

        result.IqrOutlierCount.ShouldBe(2);
        result.LowerFence.ShouldBeGreaterThan(-100);
        result.UpperFence.ShouldBeLessThan(100);
    }

    [Fact]
    public void Detect_FindsNothingWhenEveryValueIsIdentical()
    {
        // A zero interquartile range would put both fences on the same point and flag every value
        // that differs by any amount, which for a constant column would be none — but the guard is
        // what stops a near-constant column reporting a hundred per cent outliers.
        var values = new double[] { 5, 5, 5, 5, 5, 5 };

        var result = OutlierDetector.Detect("value", values);

        result.IqrOutlierCount.ShouldBe(0);
        result.ZScoreOutlierCount.ShouldBe(0);
    }

    [Fact]
    public void Detect_HandlesAnEmptyColumn()
    {
        var result = OutlierDetector.Detect("value", Array.Empty<double>());

        result.EvaluatedCount.ShouldBe(0);
        result.HasOutliers.ShouldBeFalse();
    }

    [Fact]
    public void Detect_CapsTheNumberOfExamplesItKeeps()
    {
        // 100 ordinary values and 10 far above them — few enough that they stay outside the fences
        // rather than dragging the upper quartile up to meet them.
        var values = Enumerable.Range(1, 100).Select(i => (double)i)
            .Concat(Enumerable.Range(1, 10).Select(i => 10_000d + i))
            .ToArray();

        var result = OutlierDetector.Detect("value", values, maxExamples: 5);

        result.IqrOutlierCount.ShouldBe(10);
        result.ExampleValues.Count.ShouldBe(5);
    }

    [Fact]
    public void Detect_RanksExamplesByDistanceFromTheMean()
    {
        var values = new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 60, 200 };

        var result = OutlierDetector.Detect("value", values, maxExamples: 2);

        result.ExampleValues[0].ShouldBe(200);
    }

    [Fact]
    public void Detect_ScalesTheFencesWithTheMultiplier()
    {
        // Q1 = 3.5 and Q3 = 8.5, so IQR = 5. At 0.5 × IQR the upper fence is 11 and 18 is outside
        // it; at 3 × IQR the fence is 23.5 and 18 is inside.
        var values = new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 18 };

        var tight = OutlierDetector.Detect("value", values, iqrMultiplier: 0.5);
        var loose = OutlierDetector.Detect("value", values, iqrMultiplier: 3.0);

        tight.IqrOutlierCount.ShouldBe(1);
        loose.IqrOutlierCount.ShouldBe(0);
    }

    [Fact]
    public void BuildFiveNumberSummary_ClampsWhiskersToTheFences()
    {
        var values = new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 500 };

        var box = OutlierDetector.BuildFiveNumberSummary(values);

        box.Median.ShouldBe(6);
        box.Outliers.ShouldContain(500);

        // The whisker stops at the last value inside the fence rather than reaching the outlier,
        // which is what makes a box plot readable when one point is far out.
        box.Maximum.ShouldBe(10);
    }

    [Fact]
    public void BuildFiveNumberSummary_HandlesAnEmptyColumn()
    {
        var box = OutlierDetector.BuildFiveNumberSummary(Array.Empty<double>());

        box.Count.ShouldBe(0);
        box.Outliers.ShouldBeEmpty();
    }
}
