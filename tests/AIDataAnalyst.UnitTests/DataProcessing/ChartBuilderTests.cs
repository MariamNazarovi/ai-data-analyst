using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.DataProcessing.Charts;
using AIDataAnalyst.Application.DataProcessing.Profiling;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.UnitTests.TestSupport;
using Shouldly;

namespace AIDataAnalyst.UnitTests.DataProcessing;

public class ChartBuilderTests
{
    private readonly ChartBuilder _builder = new(new DataProcessingOptions());

    [Fact]
    public void BuildFromProfile_ChoosesChartsFromTheColumnRoles()
    {
        var charts = _builder.BuildFromProfile(SampleProfile.Value);

        charts.ShouldContain(c => c.Type == ChartType.Histogram);
        charts.ShouldContain(c => c.Type == ChartType.Line);
        charts.ShouldContain(c => c.Type == ChartType.Heatmap);
        charts.ShouldContain(c =>
            c.Type == ChartType.Bar || c.Type == ChartType.HorizontalBar || c.Type == ChartType.Pie);
    }

    [Fact]
    public void BuildFromProfile_EmitsDataAndNothingExecutable()
    {
        // Every chart is a type from a closed enum plus numbers and labels. Nothing in the payload
        // is code, and no language model is involved in choosing or filling it.
        foreach (var chart in _builder.BuildFromProfile(SampleProfile.Value))
        {
            Enum.IsDefined(chart.Type).ShouldBeTrue();
            chart.Id.ShouldNotBeNullOrWhiteSpace();
            chart.Rationale.ShouldNotBeNullOrWhiteSpace();

            var hasData = chart.Points.Count > 0 || chart.BoxPlots is { Count: > 0 } || chart.Heatmap is not null;
            hasData.ShouldBeTrue(chart.Id);
        }
    }

    [Fact]
    public void BuildFromProfile_GivesEveryChartAUniqueId()
    {
        var ids = _builder.BuildFromProfile(SampleProfile.Value).Select(c => c.Id).ToArray();

        ids.Distinct().Count().ShouldBe(ids.Length);
    }

    [Fact]
    public void BuildFromProfile_RespectsTheChartLimit()
    {
        var builder = new ChartBuilder(new DataProcessingOptions { MaxRecommendedCharts = 3 });

        builder.BuildFromProfile(SampleProfile.Value).Count.ShouldBe(3);
    }

    [Fact]
    public void BuildFromProfile_PutsTheTrendFirst()
    {
        _builder.BuildFromProfile(SampleProfile.Value)[0].Type.ShouldBe(ChartType.Line);
    }

    [Fact]
    public void BuildFromProfile_ReturnsNothingForADatasetWithNothingToPlot()
    {
        var data = TestData.Table(
            new[] { "Id" },
            Enumerable.Range(1, 20).Select(i => new string?[] { $"ID-{i}" }).ToArray());

        var profile = new DataProfiler(new DataProcessingOptions()).Profile(data);

        _builder.BuildFromProfile(profile).ShouldBeEmpty();
    }

    [Fact]
    public void BuildFromProfile_MakesTheHeatmapSquareAndBounded()
    {
        var heatmap = _builder.BuildFromProfile(SampleProfile.Value)
            .Single(c => c.Type == ChartType.Heatmap).Heatmap!;

        heatmap.Values.Count.ShouldBe(heatmap.XLabels.Count);
        heatmap.Values.SelectMany(r => r).ShouldAllBe(v => v >= -1 && v <= 1);
    }
}
