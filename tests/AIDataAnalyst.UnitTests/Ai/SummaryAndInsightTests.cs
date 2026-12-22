using System.Text.Json;
using AIDataAnalyst.Application.Ai;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Query;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.UnitTests.TestSupport;
using Shouldly;

namespace AIDataAnalyst.UnitTests.Ai;

public class DatasetSummaryBuilderTests
{
    [Fact]
    public void Build_StaysWithinTheConfiguredSizeBudget()
    {
        var options = new DatasetSummaryOptions { MaxSerialisedChars = 6_000 };

        var summary = new DatasetSummaryBuilder(options).Build(SampleProfile.Value, "sample-sales.csv");

        JsonSerializer.Serialize(summary).Length.ShouldBeLessThanOrEqualTo(6_000);
    }

    [Fact]
    public void Build_CapsSampleRowsAndTruncatesLongValues()
    {
        var options = new DatasetSummaryOptions { MaxSampleRows = 3, MaxValueLength = 5 };

        var summary = new DatasetSummaryBuilder(options).Build(SampleProfile.Value, "sample-sales.csv");

        summary.SampleRows.Count.ShouldBe(3);
        summary.SampleRows.SelectMany(r => r.Values)
            .Where(v => v is not null)
            .ShouldAllBe(v => v!.Length <= 6);
    }

    [Fact]
    public void Build_CarriesTheComputedStatisticsRatherThanRawRows()
    {
        var summary = new DatasetSummaryBuilder(new DatasetSummaryOptions())
            .Build(SampleProfile.Value, "sample-sales.csv");

        summary.RowCount.ShouldBe(1512);
        summary.Columns.Single(c => c.Name == "Revenue").Mean.ShouldNotBeNull();
        summary.Quality.DuplicateRows.ShouldBe(12);
        summary.NotableCorrelations.ShouldNotBeEmpty();
    }

    [Fact]
    public void Build_DropsSampleRowsBeforeColumnsWhenTheBudgetIsTight()
    {
        // Sample rows are context; column statistics are substance. Under pressure the context goes.
        var options = new DatasetSummaryOptions { MaxSerialisedChars = 3_500 };

        var summary = new DatasetSummaryBuilder(options).Build(SampleProfile.Value, "sample-sales.csv");

        summary.SampleRows.ShouldBeEmpty();
        summary.Columns.ShouldNotBeEmpty();
    }
}

public class HeuristicInsightGeneratorTests
{
    private readonly DatasetAnalysisResult _result =
        new HeuristicInsightGenerator().Generate(SampleProfile.Value, "sample-sales.csv");

    [Fact]
    public void Generate_ProducesEverySection()
    {
        _result.ExecutiveSummary.ShouldNotBeNullOrWhiteSpace();
        _result.KeyInsights.Count.ShouldBeInRange(3, 8);
        _result.DataQualityFindings.ShouldNotBeEmpty();
        _result.Trends.ShouldNotBeEmpty();
        _result.Recommendations.ShouldNotBeEmpty();
        _result.GeneratedBy.ShouldBe(InsightGenerator.Heuristic);
    }

    [Fact]
    public void Generate_CitesFiguresFromTheProfile()
    {
        _result.ExecutiveSummary.ShouldContain("1,512");
        _result.ExecutiveSummary.ShouldContain("12 rows");
    }

    [Fact]
    public void Generate_CaveatsCorrelationInsights()
    {
        var relationship = _result.KeyInsights.FirstOrDefault(i => i.Category == "relationship");

        relationship.ShouldNotBeNull();
        relationship.Detail.ShouldContain("does not establish");
    }
}

public class QueryResultNarratorTests
{
    private readonly QueryResultNarrator _narrator = new();

    [Fact]
    public void Narrate_StatesASingleValue()
    {
        var result = new QueryResult
        {
            Columns = new[] { new QueryColumn { Name = "average_revenue" } },
            Rows = new[] { new object?[] { 4521.337 } }
        };

        _narrator.Narrate(new AnalysisPlan(), "average of Revenue", result)
            .ShouldBe("The average of Revenue is 4,521.34.");
    }

    [Fact]
    public void Narrate_ListsGroupedResults()
    {
        var result = new QueryResult
        {
            Columns = new[] { new QueryColumn { Name = "group" }, new QueryColumn { Name = "total" } },
            Rows = new[]
            {
                new object?[] { "Furniture", 90000d },
                new object?[] { "Sports", 30000d }
            }
        };

        var text = _narrator.Narrate(new AnalysisPlan(), "total of Revenue for each Category", result);

        text.ShouldContain("Furniture: 90,000");
        text.ShouldContain("3×");
    }

    [Fact]
    public void Narrate_ExplainsAnEmptyResult()
    {
        var result = new QueryResult { Columns = new[] { new QueryColumn { Name = "x" } } };

        _narrator.Narrate(new AnalysisPlan(), "row count", result).ShouldContain("No rows matched");
    }
}
