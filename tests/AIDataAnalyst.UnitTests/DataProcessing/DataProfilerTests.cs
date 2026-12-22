using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.DataProcessing.Profiling;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.UnitTests.TestSupport;
using Shouldly;

namespace AIDataAnalyst.UnitTests.DataProcessing;

public class DataProfilerTests
{
    private readonly DataProfiler _profiler = new(new DataProcessingOptions());

    [Fact]
    public void Profile_CountsRowsColumnsAndMissingCells()
    {
        var data = TestData.Table(
            new[] { "Name", "Score" },
            new[] { "a", "10" },
            new[] { "b", null },
            new[] { null, "30" },
            new[] { "d", "40" });

        var profile = _profiler.Profile(data);

        profile.RowCount.ShouldBe(4);
        profile.ColumnCount.ShouldBe(2);
        profile.MissingCells.ShouldBe(2);
        profile.MissingPercentage.ShouldBe(25);
    }

    [Fact]
    public void Profile_CountsExactDuplicateRows()
    {
        var data = TestData.Table(
            new[] { "A", "B" },
            new[] { "1", "x" },
            new[] { "1", "x" },
            new[] { "1", "x" },
            new[] { "2", "y" });

        var profile = _profiler.Profile(data);

        profile.DuplicateRowCount.ShouldBe(2);
        profile.DuplicateRowPercentage.ShouldBe(50);
    }

    [Fact]
    public void Profile_DoesNotTreatRowsAsDuplicatesWhenJoinedValuesCollide()
    {
        // Joined with a comma, ("a,b", "c") and ("a", "b,c") produce the same key. The profiler
        // joins on a separator that cannot occur in a cell, so they stay distinct.
        var data = TestData.Table(
            new[] { "First", "Second" },
            new[] { "a,b", "c" },
            new[] { "a", "b,c" });

        _profiler.Profile(data).DuplicateRowCount.ShouldBe(0);
    }

    [Fact]
    public void Profile_ComputesNumericStatisticsOnlyForNumericColumns()
    {
        var data = TestData.Table(
            new[] { "Region", "Revenue" },
            Enumerable.Range(1, 20)
                .Select(i => new string?[] { i % 2 == 0 ? "North" : "South", (i * 10).ToString() })
                .ToArray());

        var profile = _profiler.Profile(data);

        var revenue = profile.Columns.Single(c => c.Name == "Revenue");
        revenue.Role.ShouldBe(ColumnRole.Numeric);
        revenue.Numeric.ShouldNotBeNull();
        revenue.Numeric!.Mean.ShouldBe(105);
        revenue.Categorical.ShouldBeNull();

        var region = profile.Columns.Single(c => c.Name == "Region");
        region.Role.ShouldBe(ColumnRole.Categorical);
        region.Numeric.ShouldBeNull();
        region.Categorical!.UniqueCount.ShouldBe(2);
    }

    [Fact]
    public void Profile_ProducesAScoreBetweenZeroAndOneHundred()
    {
        var data = TestData.Table(new[] { "A" }, new[] { "1" }, new[] { "2" });

        _profiler.Profile(data).QualityScore.ShouldBeInRange(0, 100);
    }

    [Fact]
    public void Profile_StoresABoundedSampleOfRows()
    {
        var data = TestData.Table(
            new[] { "N" },
            Enumerable.Range(1, 500).Select(i => new string?[] { i.ToString() }).ToArray());

        var profile = new DataProfiler(new DataProcessingOptions { SampleRowCount = 5 }).Profile(data);

        profile.SampleRows.Count.ShouldBe(5);
    }

    [Fact]
    public void Profile_HandlesRaggedRows()
    {
        var data = TestData.Table(
            new[] { "A", "B", "C" },
            new[] { "1", "2", "3" },
            new[] { "4" });

        var profile = _profiler.Profile(data);

        profile.Columns.Single(c => c.Name == "C").MissingCount.ShouldBe(1);
    }

    [Fact]
    public void Profile_SupportsCancellation()
    {
        var data = TestData.Table(new[] { "A" }, new[] { "1" });
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Should.Throw<OperationCanceledException>(() => _profiler.Profile(data, cancellation.Token));
    }

    /// <summary>
    /// Runs the whole profiler over the committed sample file and checks that it finds each of the
    /// problems that were deliberately planted in it.
    /// </summary>
    /// <remarks>
    /// The expected figures come from inspecting the file directly with shell tools, not from
    /// running this code — so the test checks the profiler against the data rather than against
    /// itself.
    /// </remarks>
    [Fact]
    public async Task Profile_FindsThePlantedProblemsInTheSampleDataset()
    {
        var data = await TestData.LoadSampleSalesAsync();

        var profile = _profiler.Profile(data);

        profile.RowCount.ShouldBe(1512);
        profile.ColumnCount.ShouldBe(11);
        profile.DuplicateRowCount.ShouldBe(12);

        Column(profile, "OrderId").Role.ShouldBe(ColumnRole.Identifier);
        Column(profile, "Date").Role.ShouldBe(ColumnRole.Temporal);
        Column(profile, "Category").Role.ShouldBe(ColumnRole.Categorical);
        Column(profile, "Revenue").Role.ShouldBe(ColumnRole.Numeric);
        Column(profile, "Quantity").DataType.ShouldBe(ColumnDataType.Integer);

        // "NA" is a missing-value marker, not a category of discount.
        Column(profile, "Discount").MissingCount.ShouldBe(67);
        Column(profile, "Discount").Role.ShouldBe(ColumnRole.Numeric);
        Column(profile, "Customer").MissingCount.ShouldBe(30);
        Column(profile, "Profit").MissingCount.ShouldBe(57);

        profile.QualityIssues.ShouldContain(i => i.Code == "duplicate_rows");
        profile.QualityIssues.ShouldContain(i => i.Code == "inconsistent_categories" && i.ColumnName == "Region");
        profile.QualityIssues.ShouldContain(i => i.Code == "missing_values" && i.ColumnName == "Discount");
        profile.QualityIssues.ShouldContain(i => i.Code == "outliers" && i.ColumnName == "Revenue");

        // Revenue and profit are derived from each other, so they must correlate strongly.
        profile.Correlations.AllPairs.ShouldContain(p =>
            (p.ColumnA == "Revenue" && p.ColumnB == "Profit" || p.ColumnA == "Profit" && p.ColumnB == "Revenue")
            && p.Coefficient > 0.8);
    }

    private static Application.Models.Profiling.ColumnProfile Column(
        Application.Models.Profiling.DatasetProfile profile,
        string name) =>
        profile.Columns.Single(c => c.Name == name);
}
