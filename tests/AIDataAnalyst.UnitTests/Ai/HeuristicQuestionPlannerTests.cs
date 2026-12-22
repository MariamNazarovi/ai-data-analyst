using AIDataAnalyst.Application.Ai;
using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Query;
using AIDataAnalyst.Domain.Enums;
using Shouldly;

namespace AIDataAnalyst.UnitTests.Ai;

/// <summary>
/// The keyword planner is what answers questions when no model is configured, so it has to handle
/// every question the UI suggests.
/// </summary>
public class HeuristicQuestionPlannerTests
{
    private readonly HeuristicQuestionPlanner _planner = new();

    private static readonly DatasetSchema Schema = new(
        "dataset",
        new[]
        {
            Column("Customer", "customer", ColumnRole.Categorical),
            Column("Category", "category", ColumnRole.Categorical),
            Column("Region", "region", ColumnRole.Categorical),
            Column("Revenue", "revenue", ColumnRole.Numeric),
            Column("UnitPrice", "unitprice", ColumnRole.Numeric),
            Column("Date", "date", ColumnRole.Temporal)
        },
        rowCount: 1000);

    [Fact]
    public void Plan_ReadsAnAverage()
    {
        var plan = _planner.Plan("What is the average revenue?", Schema);

        plan.Intent.ShouldBe(PlanIntents.Aggregate);
        plan.Aggregation.ShouldBe(PlanAggregations.Average);
        plan.TargetColumn.ShouldBe("Revenue");
        plan.GroupByColumn.ShouldBeNull();
    }

    [Fact]
    public void Plan_ReadsATotal()
    {
        var plan = _planner.Plan("total revenue", Schema);

        plan.Aggregation.ShouldBe(PlanAggregations.Sum);
        plan.TargetColumn.ShouldBe("Revenue");
    }

    [Fact]
    public void Plan_ReadsAGroupedAggregate()
    {
        var plan = _planner.Plan("Show the average revenue by region", Schema);

        plan.Intent.ShouldBe(PlanIntents.Aggregate);
        plan.GroupByColumn.ShouldBe("Region");
    }

    [Fact]
    public void Plan_ReadsATopNRanking()
    {
        var plan = _planner.Plan("Show the top 10 customers by revenue", Schema);

        plan.Intent.ShouldBe(PlanIntents.TopN);
        plan.GroupByColumn.ShouldBe("Customer");
        plan.TargetColumn.ShouldBe("Revenue");
        plan.Limit.ShouldBe(10);
        plan.Descending.ShouldBeTrue();
    }

    [Fact]
    public void Plan_ReadsWhichCategoryPerformsBest()
    {
        var plan = _planner.Plan("Which category has the highest total revenue?", Schema);

        plan.Intent.ShouldBe(PlanIntents.TopN);
        plan.GroupByColumn.ShouldBe("Category");
        plan.Aggregation.ShouldBe(PlanAggregations.Sum);
    }

    [Fact]
    public void Plan_ReadsTheLowestAsAscending()
    {
        var plan = _planner.Plan("Which region has the lowest revenue?", Schema);

        plan.Descending.ShouldBeFalse();
    }

    [Fact]
    public void Plan_ReadsARowCount()
    {
        _planner.Plan("How many orders are there?", Schema).Intent.ShouldBe(PlanIntents.Count);
    }

    [Fact]
    public void Plan_ReadsADistinctCount()
    {
        var plan = _planner.Plan("How many unique customers are there?", Schema);

        plan.Intent.ShouldBe(PlanIntents.Count);
        plan.Aggregation.ShouldBe(PlanAggregations.CountDistinct);
        plan.TargetColumn.ShouldBe("Customer");
    }

    [Fact]
    public void Plan_ReadsATrendOverTime()
    {
        var plan = _planner.Plan("How did revenue change over time?", Schema);

        plan.Intent.ShouldBe(PlanIntents.Trend);
        plan.TimeColumn.ShouldBe("Date");
        plan.TargetColumn.ShouldBe("Revenue");
    }

    [Theory]
    [InlineData("Which columns are most correlated?", PlanIntents.Correlation)]
    [InlineData("What are the biggest outliers?", PlanIntents.Outliers)]
    [InlineData("Are there any data quality problems?", PlanIntents.Quality)]
    [InlineData("What are the most important insights?", PlanIntents.Schema)]
    [InlineData("What columns are there?", PlanIntents.Schema)]
    public void Plan_RoutesTheSuggestedQuestionsToTheProfile(string question, string expectedIntent)
    {
        _planner.Plan(question, Schema).Intent.ShouldBe(expectedIntent);
    }

    [Fact]
    public void Plan_PrefersTheLongerColumnNameWhenOneContainsAnother()
    {
        // "UnitPrice" and "Price" would both match "unit price"; the more specific one should win.
        var schema = new DatasetSchema(
            "dataset",
            new[]
            {
                Column("Price", "price", ColumnRole.Numeric),
                Column("Unit Price", "unit_price", ColumnRole.Numeric)
            },
            100);

        _planner.Plan("average unit price", schema).TargetColumn.ShouldBe("Unit Price");
    }

    [Fact]
    public void Plan_SaysSoWhenItCannotMatchTheQuestion()
    {
        // An honest "I could not work that out" beats a confident guess at the wrong column.
        var plan = _planner.Plan("What will the weather be tomorrow?", Schema);

        plan.Intent.ShouldBe(PlanIntents.Unsupported);
        plan.UnsupportedReason.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Plan_AlwaysExplainsHowItReadTheQuestion()
    {
        _planner.Plan("average revenue by region", Schema).Interpretation.ShouldNotBeNullOrWhiteSpace();
    }

    private static SchemaColumn Column(string name, string sqlName, ColumnRole role) => new()
    {
        Name = name,
        SqlName = sqlName,
        Role = role,
        SqlType = role == ColumnRole.Numeric ? "REAL" : "TEXT",
        NonMissingCount = 1000
    };
}
