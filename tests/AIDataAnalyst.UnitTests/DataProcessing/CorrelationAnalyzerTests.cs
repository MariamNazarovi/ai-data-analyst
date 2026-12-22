using AIDataAnalyst.Application.DataProcessing.Statistics;
using Shouldly;

namespace AIDataAnalyst.UnitTests.DataProcessing;

public class CorrelationAnalyzerTests
{
    [Fact]
    public void Pearson_ReturnsOneForAPerfectPositiveRelationship()
    {
        var x = ToNullable(1, 2, 3, 4, 5);
        var y = ToNullable(2, 4, 6, 8, 10);

        var (coefficient, sampleSize) = CorrelationAnalyzer.Pearson(x, y);

        coefficient.ShouldBe(1d, 0.0001);
        sampleSize.ShouldBe(5);
    }

    [Fact]
    public void Pearson_ReturnsMinusOneForAPerfectInverseRelationship()
    {
        var x = ToNullable(1, 2, 3, 4, 5);
        var y = ToNullable(10, 8, 6, 4, 2);

        var (coefficient, _) = CorrelationAnalyzer.Pearson(x, y);

        coefficient.ShouldBe(-1d, 0.0001);
    }

    [Fact]
    public void Pearson_ReturnsAKnownValueForAnImperfectRelationship()
    {
        // Worked through by hand: n = 5, Σx = 15, Σy = 26, Σxy = 96, Σx² = 55, Σy² = 182.
        // r = (5·96 - 15·26) / sqrt((5·55 - 15²)(5·182 - 26²)) = 90 / sqrt(50 · 234) ≈ 0.8321.
        var x = ToNullable(1, 2, 3, 4, 5);
        var y = ToNullable(2, 4, 5, 4, 11);

        var (coefficient, _) = CorrelationAnalyzer.Pearson(x, y);

        coefficient.ShouldBe(90d / Math.Sqrt(50 * 234), 0.0001);
    }

    [Fact]
    public void Pearson_UsesOnlyRowsWhereBothValuesArePresent()
    {
        // Listwise deletion across a whole wide dataset can throw away most of the rows. Comparing
        // each pair on its own overlap is what keeps a correlation computed from real data.
        var x = new double?[] { 1, 2, null, 4, 5 };
        var y = new double?[] { 2, 4, 6, null, 10 };

        var (coefficient, sampleSize) = CorrelationAnalyzer.Pearson(x, y);

        sampleSize.ShouldBe(3);
        coefficient.ShouldBe(1d, 0.0001);
    }

    [Fact]
    public void Pearson_ReturnsZeroWhenAColumnIsConstant()
    {
        // A correlation with a constant is undefined rather than zero. Zero is returned so the
        // matrix stays finite, and the sample size lets a caller tell the cases apart.
        var x = ToNullable(1, 2, 3, 4, 5);
        var y = ToNullable(7, 7, 7, 7, 7);

        var (coefficient, sampleSize) = CorrelationAnalyzer.Pearson(x, y);

        coefficient.ShouldBe(0);
        sampleSize.ShouldBe(5);
    }

    [Fact]
    public void Pearson_ReportsTooFewOverlappingRows()
    {
        var x = new double?[] { 1, null, null };
        var y = new double?[] { 2, null, null };

        var (coefficient, sampleSize) = CorrelationAnalyzer.Pearson(x, y);

        sampleSize.ShouldBe(1);
        coefficient.ShouldBe(0);
    }

    [Fact]
    public void Analyse_BuildsASymmetricMatrixWithOnesOnTheDiagonal()
    {
        var columns = new[]
        {
            new NumericColumnValues("a", ToNullable(1, 2, 3, 4, 5)),
            new NumericColumnValues("b", ToNullable(2, 4, 6, 8, 10)),
            new NumericColumnValues("c", ToNullable(5, 3, 8, 1, 9))
        };

        var matrix = CorrelationAnalyzer.Analyse(columns);

        matrix.Columns.Count.ShouldBe(3);

        for (var i = 0; i < 3; i++)
        {
            matrix.Values[i][i].ShouldBe(1d);

            for (var j = 0; j < 3; j++)
            {
                matrix.Values[i][j].ShouldBe(matrix.Values[j][i]);
            }
        }
    }

    [Fact]
    public void Analyse_SortsPairsByAbsoluteStrength()
    {
        var columns = new[]
        {
            new NumericColumnValues("a", ToNullable(1, 2, 3, 4, 5)),
            new NumericColumnValues("b", ToNullable(2, 4, 6, 8, 10)),
            new NumericColumnValues("c", ToNullable(3, 1, 4, 1, 5))
        };

        var matrix = CorrelationAnalyzer.Analyse(columns);

        matrix.AllPairs.Count.ShouldBe(3);
        matrix.AllPairs[0].Coefficient.ShouldBe(1d, 0.0001);

        // A perfect relationship must rank above a partial one.
        Math.Abs(matrix.AllPairs[0].Coefficient)
            .ShouldBeGreaterThanOrEqualTo(Math.Abs(matrix.AllPairs[^1].Coefficient));
    }

    [Fact]
    public void Analyse_SeparatesPositiveAndNegativePairs()
    {
        var columns = new[]
        {
            new NumericColumnValues("up", ToNullable(1, 2, 3, 4, 5)),
            new NumericColumnValues("down", ToNullable(5, 4, 3, 2, 1))
        };

        var matrix = CorrelationAnalyzer.Analyse(columns);

        matrix.StrongestNegative.Count.ShouldBe(1);
        matrix.StrongestNegative[0].Coefficient.ShouldBe(-1d, 0.0001);
        matrix.StrongestPositive.ShouldBeEmpty();
    }

    [Fact]
    public void Analyse_ReturnsEmptyWithFewerThanTwoColumns()
    {
        var matrix = CorrelationAnalyzer.Analyse(new[]
        {
            new NumericColumnValues("only", ToNullable(1, 2, 3))
        });

        matrix.IsEmpty.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0.95, "very strong")]
    [InlineData(-0.85, "very strong")]
    [InlineData(0.7, "strong")]
    [InlineData(0.5, "moderate")]
    [InlineData(-0.3, "weak")]
    [InlineData(0.05, "negligible")]
    public void DescribeStrength_UsesTheConventionalBands(double coefficient, string expected)
    {
        CorrelationAnalyzer.DescribeStrength(coefficient).ShouldBe(expected);
    }

    [Fact]
    public void Caveat_StatesThatCorrelationIsNotCausation()
    {
        // The wording is part of the contract: the API, the report and the chat all return this
        // same constant, so a client cannot render coefficients without the warning beside them.
        CorrelationAnalyzer.Caveat.ShouldContain("not causation");
    }

    private static double?[] ToNullable(params double[] values) =>
        values.Select(v => (double?)v).ToArray();
}
