using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.DataProcessing.Profiling;
using AIDataAnalyst.Application.DataProcessing.Quality;
using AIDataAnalyst.Application.Models.Profiling;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.UnitTests.TestSupport;
using Shouldly;

namespace AIDataAnalyst.UnitTests.DataProcessing;

public class DataQualityAnalyzerTests
{
    private readonly DataProfiler _profiler = new(new DataProcessingOptions());

    [Fact]
    public void Analyse_ReportsNothingForCleanData()
    {
        var data = TestData.Table(
            new[] { "Region", "Revenue" },
            Enumerable.Range(1, 40)
                .Select(i => new string?[] { i % 2 == 0 ? "North" : "South", (100 + i).ToString() })
                .ToArray());

        _profiler.Profile(data).QualityIssues.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(2, DataQualitySeverity.Info)]
    [InlineData(10, DataQualitySeverity.Warning)]
    [InlineData(40, DataQualitySeverity.Critical)]
    public void Analyse_ScalesMissingValueSeverityWithTheShareMissing(int missingOutOf100, DataQualitySeverity expected)
    {
        var rows = Enumerable.Range(1, 100)
            .Select(i => new string?[] { i <= missingOutOf100 ? null : i.ToString() })
            .ToArray();

        var profile = _profiler.Profile(TestData.Table(new[] { "Score" }, rows));

        profile.QualityIssues.Single(i => i.Code == "missing_values").Severity.ShouldBe(expected);
    }

    [Fact]
    public void Analyse_RecommendsTheMedianForASkewedNumericColumn()
    {
        // The example in the brief: missing values in a skewed column should get median imputation
        // advice, because the mean is dragged towards the tail.
        var values = Enumerable.Range(1, 90).Select(i => i <= 80 ? "10" : "1000").ToList();
        values.AddRange(Enumerable.Repeat<string>(null!, 10));

        var profile = _profiler.Profile(TestData.Table(
            new[] { "Income" },
            values.Select(v => new string?[] { v }).ToArray()));

        profile.QualityIssues.Single(i => i.Code == "missing_values")
            .SuggestedFix.ShouldContain("Median", Case.Insensitive);
    }

    [Fact]
    public void Analyse_FlagsValuesThatDoNotParseInATypedColumn()
    {
        var rows = Enumerable.Range(1, 50).Select(i => new string?[] { i.ToString() })
            .Append(new string?[] { "twelve" })
            .Append(new string?[] { "abc" })
            .ToArray();

        var profile = _profiler.Profile(TestData.Table(new[] { "Amount" }, rows));

        var issue = profile.QualityIssues.Single(i => i.Code == "invalid_numbers");
        issue.AffectedCount.ShouldBe(2);
        issue.ExampleValues.ShouldContain("twelve");
    }

    [Fact]
    public void Analyse_FlagsInvalidDatesInADateColumn()
    {
        var rows = Enumerable.Range(1, 30)
            .Select(i => new string?[] { new DateTime(2024, 1, 1).AddDays(i).ToString("yyyy-MM-dd") })
            .Append(new string?[] { "31/02/2024x" })
            .ToArray();

        var profile = _profiler.Profile(TestData.Table(new[] { "OrderDate" }, rows));

        profile.QualityIssues.ShouldContain(i => i.Code == "invalid_dates");
    }

    [Fact]
    public void Analyse_FlagsCategoriesThatDifferOnlyByCase()
    {
        var rows = Enumerable.Range(0, 60)
            .Select(i => new string?[] { (i % 3) switch { 0 => "North", 1 => "north", _ => "South" } })
            .ToArray();

        var profile = _profiler.Profile(TestData.Table(new[] { "Region" }, rows));

        var issue = profile.QualityIssues.Single(i => i.Code == "inconsistent_categories");
        issue.ExampleValues.ShouldContain(e => e.Contains("North") && e.Contains("north"));
    }

    [Fact]
    public void Analyse_FlagsAConstantColumn()
    {
        var rows = Enumerable.Range(0, 20).Select(_ => new string?[] { "GBP" }).ToArray();

        var profile = _profiler.Profile(TestData.Table(new[] { "Currency" }, rows));

        profile.QualityIssues.ShouldContain(i => i.Code == "constant_column");
    }

    [Fact]
    public void Analyse_FlagsAnEmptyColumn()
    {
        var rows = Enumerable.Range(0, 20).Select(i => new string?[] { i.ToString(), null }).ToArray();

        var profile = _profiler.Profile(TestData.Table(new[] { "Id", "Notes" }, rows));

        profile.QualityIssues.ShouldContain(i => i.Code == "empty_column" && i.ColumnName == "Notes");
    }

    [Fact]
    public void Analyse_FlagsANumericColumnStoredAsText()
    {
        // 70% numbers, 30% junk: too messy to be typed as numeric, too numeric to be ignored.
        var rows = Enumerable.Range(0, 100)
            .Select(i => new string?[] { i % 10 < 7 ? (i * 3).ToString() : $"approx {i}" })
            .ToArray();

        var profile = _profiler.Profile(TestData.Table(new[] { "Cost" }, rows));

        profile.QualityIssues.ShouldContain(i => i.Code == "numeric_stored_as_text");
    }

    [Fact]
    public void Analyse_OrdersIssuesBySeverity()
    {
        var rows = Enumerable.Range(1, 100)
            .Select(i => new string?[] { i <= 50 ? null : i.ToString(), "same" })
            .ToArray();

        var issues = _profiler.Profile(TestData.Table(new[] { "Score", "Constant" }, rows)).QualityIssues;

        issues.First().Severity.ShouldBe(DataQualitySeverity.Critical);
    }

    [Fact]
    public void CalculateQualityScore_IsPerfectForCleanData()
    {
        DataQualityAnalyzer.CalculateQualityScore(0, 0, Array.Empty<DataQualityIssue>()).ShouldBe(100);
    }

    [Fact]
    public void CalculateQualityScore_FallsWithMissingDataAndCriticalIssues()
    {
        var issues = new[] { new DataQualityIssue { Severity = DataQualitySeverity.Critical } };

        var clean = DataQualityAnalyzer.CalculateQualityScore(0, 0, Array.Empty<DataQualityIssue>());
        var dirty = DataQualityAnalyzer.CalculateQualityScore(20, 5, issues);

        dirty.ShouldBeLessThan(clean);
        dirty.ShouldBeGreaterThanOrEqualTo(0);
    }
}
