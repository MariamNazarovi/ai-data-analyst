using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.DataProcessing.Sql;
using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Query;
using AIDataAnalyst.Domain.Enums;
using Shouldly;

namespace AIDataAnalyst.UnitTests.Sql;

/// <summary>
/// Covers the step where a model's plan becomes SQL — the point at which untrusted output must stop
/// being able to influence the text of a query.
/// </summary>
public class AnalysisPlanCompilerTests
{
    private readonly AnalysisPlanCompiler _compiler = new(new QuerySafetyOptions { MaxRows = 1000 });

    private static readonly DatasetSchema Schema = new(
        "dataset",
        new[]
        {
            Column("Region", "region", ColumnRole.Categorical),
            Column("Customer", "customer", ColumnRole.Categorical),
            Column("Revenue", "revenue", ColumnRole.Numeric),
            Column("Order Date", "order_date", ColumnRole.Temporal)
        },
        rowCount: 500);

    [Fact]
    public void Validate_AcceptsAWellFormedPlan()
    {
        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.Aggregate,
            Aggregation = PlanAggregations.Average,
            TargetColumn = "Revenue"
        };

        _compiler.Validate(plan, Schema).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Validate_RefusesAColumnThatDoesNotExist()
    {
        // The hallucination case: a plausible column name the dataset does not have. Refusing it
        // here is what stops a confident answer to a question the data cannot support.
        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.Aggregate,
            Aggregation = PlanAggregations.Average,
            TargetColumn = "Profit Margin"
        };

        var result = _compiler.Validate(plan, Schema);

        result.IsValid.ShouldBeFalse();
        result.Error!.ShouldContain("Profit Margin");
    }

    [Fact]
    public void Validate_RefusesAveragingATextColumn()
    {
        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.Aggregate,
            Aggregation = PlanAggregations.Average,
            TargetColumn = "Customer"
        };

        var result = _compiler.Validate(plan, Schema);

        result.IsValid.ShouldBeFalse();
        result.Error!.ShouldContain("Customer");
    }

    [Fact]
    public void Validate_AllowsCountingATextColumn()
    {
        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.Count,
            Aggregation = PlanAggregations.CountDistinct,
            TargetColumn = "Customer"
        };

        _compiler.Validate(plan, Schema).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Validate_RefusesATrendWithoutADateColumn()
    {
        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.Trend,
            TimeColumn = "Region",
            TargetColumn = "Revenue"
        };

        _compiler.Validate(plan, Schema).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Validate_RefusesAFilterOnAnUnknownColumn()
    {
        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.Aggregate,
            Aggregation = PlanAggregations.Sum,
            TargetColumn = "Revenue",
            Filters = { new PlanFilter { Column = "Country", Operator = FilterOperators.EqualTo, Value = "UK" } }
        };

        _compiler.Validate(plan, Schema).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Validate_RefusesAnUnknownOperator()
    {
        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.Aggregate,
            Aggregation = PlanAggregations.Sum,
            TargetColumn = "Revenue",
            Filters = { new PlanFilter { Column = "Region", Operator = "; DROP", Value = "x" } }
        };

        _compiler.Validate(plan, Schema).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Validate_RefusesAGroupedMedian()
    {
        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.Aggregate,
            Aggregation = PlanAggregations.Median,
            TargetColumn = "Revenue",
            GroupByColumn = "Region"
        };

        _compiler.Validate(plan, Schema).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Validate_PassesProfileBackedIntentsWithoutColumns()
    {
        foreach (var intent in new[] { PlanIntents.Correlation, PlanIntents.Outliers, PlanIntents.Quality })
        {
            _compiler.Validate(new AnalysisPlan { Intent = intent }, Schema).IsValid.ShouldBeTrue(intent);
        }
    }

    [Fact]
    public void Validate_RefusesAnUnsupportedPlanWithItsReason()
    {
        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.Unsupported,
            UnsupportedReason = "The dataset has no weather data."
        };

        var result = _compiler.Validate(plan, Schema);

        result.IsValid.ShouldBeFalse();
        result.Error.ShouldBe("The dataset has no weather data.");
    }

    [Fact]
    public void Compile_BindsFilterValuesAsParametersRatherThanText()
    {
        const string hostile = "North'; DROP TABLE dataset; --";

        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.Aggregate,
            Aggregation = PlanAggregations.Sum,
            TargetColumn = "Revenue",
            Filters = { new PlanFilter { Column = "Region", Operator = FilterOperators.EqualTo, Value = hostile } }
        };

        var compiled = _compiler.Compile(plan, Schema);

        // The value never appears in the statement; it travels as a parameter and is compared as data.
        compiled.Sql.ShouldNotContain("DROP");
        compiled.Sql.ShouldContain("@p0");
        compiled.Parameters["@p0"].ShouldBe(hostile);
    }

    [Fact]
    public void Compile_ResolvesDisplayNamesToSqlIdentifiers()
    {
        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.Aggregate,
            Aggregation = PlanAggregations.Average,
            TargetColumn = "Revenue",
            GroupByColumn = "Region"
        };

        var compiled = _compiler.Compile(plan, Schema);

        compiled.Sql.ShouldContain("AVG(\"revenue\")");
        compiled.Sql.ShouldContain("GROUP BY \"region\"");
    }

    [Fact]
    public void Compile_BindsNumericFilterValuesAsNumbers()
    {
        // A string comparison would sort "9" above "10"; binding as a number keeps the comparison
        // numeric.
        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.Count,
            Filters = { new PlanFilter { Column = "Revenue", Operator = FilterOperators.GreaterThan, Value = "1,000" } }
        };

        var compiled = _compiler.Compile(plan, Schema);

        compiled.Sql.ShouldContain("\"revenue\" > @p0");
        compiled.Parameters["@p0"].ShouldBe(1000d);
    }

    [Fact]
    public void Compile_EscapesLikeWildcardsInAContainsFilter()
    {
        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.Count,
            Filters = { new PlanFilter { Column = "Customer", Operator = FilterOperators.Contains, Value = "50%_off" } }
        };

        var compiled = _compiler.Compile(plan, Schema);

        compiled.Sql.ShouldContain("LIKE @p0 ESCAPE");
        compiled.Parameters["@p0"].ShouldBe("%50\\%\\_off%");
    }

    [Fact]
    public void Compile_BuildsATopNQueryWithOrderingAndLimit()
    {
        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.TopN,
            Aggregation = PlanAggregations.Sum,
            TargetColumn = "Revenue",
            GroupByColumn = "Customer",
            Limit = 5,
            Descending = true
        };

        var compiled = _compiler.Compile(plan, Schema);

        compiled.Sql.ShouldContain("SUM(\"revenue\")");
        compiled.Sql.ShouldContain("GROUP BY \"customer\"");
        compiled.Sql.ShouldContain("DESC");
        compiled.Sql.ShouldEndWith("LIMIT 5");
    }

    [Fact]
    public void Compile_ClampsALimitAboveTheMaximum()
    {
        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.TopN,
            Aggregation = PlanAggregations.Sum,
            TargetColumn = "Revenue",
            GroupByColumn = "Customer",
            Limit = 5_000_000
        };

        _compiler.Compile(plan, Schema).Sql.ShouldEndWith("LIMIT 1000");
    }

    [Fact]
    public void Compile_ExpressesTheMedianWithoutAMedianFunction()
    {
        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.Aggregate,
            Aggregation = PlanAggregations.Median,
            TargetColumn = "Revenue"
        };

        var compiled = _compiler.Compile(plan, Schema);

        // SQLite has no MEDIAN; the compiled form averages the middle row or rows.
        compiled.Sql.ShouldNotContain("MEDIAN(");
        compiled.Sql.ShouldContain("OFFSET");
    }

    [Theory]
    [InlineData("month", "'%Y-%m'")]
    [InlineData("year", "'%Y'")]
    [InlineData("day", "'%Y-%m-%d'")]
    public void Compile_BucketsATrendByTheRequestedGranularity(string granularity, string expectedFormat)
    {
        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.Trend,
            TimeColumn = "Order Date",
            TimeGranularity = granularity,
            TargetColumn = "Revenue",
            Aggregation = PlanAggregations.Sum
        };

        var compiled = _compiler.Compile(plan, Schema);

        compiled.Sql.ShouldContain(expectedFormat);
        compiled.Sql.ShouldContain("ORDER BY \"period\" ASC");
    }

    [Fact]
    public void Compile_RefusesToCompileAProfileBackedIntent()
    {
        Should.Throw<InvalidOperationException>(() =>
            _compiler.Compile(new AnalysisPlan { Intent = PlanIntents.Correlation }, Schema));
    }

    private static SchemaColumn Column(string name, string sqlName, ColumnRole role) => new()
    {
        Name = name,
        SqlName = sqlName,
        SqlType = role == ColumnRole.Numeric ? "REAL" : "TEXT",
        Role = role,
        NonMissingCount = 500
    };
}
