using System.Globalization;
using System.Net;
using System.Text.Json;
using AIDataAnalyst.API.Controllers;
using AIDataAnalyst.Application.Dtos.Datasets;
using AIDataAnalyst.IntegrationTests.Infrastructure;
using Shouldly;

namespace AIDataAnalyst.IntegrationTests;

/// <summary>
/// The read side of the dataset API, against a sample file uploaded and profiled once.
/// </summary>
[Collection(SampleDatasetCollection.Name)]
public class DatasetEndpointTests
{
    private readonly SampleDatasetFixture _fixture;
    private HttpClient Client => _fixture.Client;
    private string Base => $"/api/datasets/{_fixture.DatasetId}";

    public DatasetEndpointTests(SampleDatasetFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task GetById_ReturnsTheDatasetWithColumnsAndOverview()
    {
        var dataset = await Client.GetDataAsync<DatasetDetailDto>(Base);

        dataset.FileName.ShouldBe("sample-sales.csv");
        dataset.FileType.ShouldBe("CSV");
        dataset.ProcessingStatus.ShouldBe("Completed");
        dataset.RowCount.ShouldBe(1512);
        dataset.ColumnCount.ShouldBe(11);
        dataset.Columns.Count.ShouldBe(11);
        dataset.Columns.Select(c => c.Name).ShouldContain("Revenue");

        dataset.Overview.ShouldNotBeNull();
        dataset.Overview.DuplicateRows.ShouldBe(12);
        dataset.Overview.QualityScore.ShouldBeInRange(0, 100);
    }

    [Fact]
    public async Task GetAll_ListsTheDataset()
    {
        var page = await Client.GetDataAsync<PagedPayload<DatasetSummaryDto>>("/api/datasets?page=1&pageSize=10");

        page.Items.ShouldContain(d => d.Id == _fixture.DatasetId);
        page.TotalCount.ShouldBeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task GetAll_FiltersBySearchTerm()
    {
        var hit = await Client.GetDataAsync<PagedPayload<DatasetSummaryDto>>("/api/datasets?search=sample");
        var miss = await Client.GetDataAsync<PagedPayload<DatasetSummaryDto>>("/api/datasets?search=nothing-matches");

        hit.Items.ShouldNotBeEmpty();
        miss.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task Preview_ReturnsOnePageRatherThanTheWholeDataset()
    {
        var preview = await Client.GetDataAsync<DataPreviewDto>($"{Base}/preview?page=2&pageSize=25");

        preview.Rows.Count.ShouldBe(25);
        preview.Page.ShouldBe(2);
        preview.TotalRows.ShouldBe(1512);
        preview.TotalPages.ShouldBe(61);
        preview.Columns.ShouldContain("revenue");
    }

    [Fact]
    public async Task Preview_SortsNumericallyInTheDatabase()
    {
        // Revenue is stored as REAL in the sandbox, so a descending sort puts 14696 above 9999 — a
        // text sort would not.
        var preview = await Client.GetDataAsync<DataPreviewDto>(
            $"{Base}/preview?pageSize=5&sortColumn=Revenue&sortDescending=true");

        var revenueIndex = preview.Columns.ToList().IndexOf("revenue");
        var values = preview.Rows.Select(r => ((JsonElement)r[revenueIndex]!).GetDouble()).ToArray();

        values.ShouldBe(values.OrderByDescending(v => v).ToArray());
        values[0].ShouldBe(14696.66, 0.01);
    }

    [Fact]
    public async Task Preview_SearchesAcrossColumns()
    {
        var preview = await Client.GetDataAsync<DataPreviewDto>($"{Base}/preview?search=Standing%20Desk&pageSize=200");

        preview.TotalRows.ShouldBeGreaterThan(0);
        preview.TotalRows.ShouldBeLessThan(1512);
    }

    [Fact]
    public async Task Preview_RefusesAnOversizedPage()
    {
        var response = await Client.GetAsync($"{Base}/preview?pageSize=5000");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.ReadEnvelopeAsync()).ValidationErrors!.ShouldContainKey("pageSize");
    }

    [Fact]
    public async Task Profile_ReportsColumnsAndPlantedQualityIssues()
    {
        var profile = await Client.GetDataAsync<DatasetProfileDto>($"{Base}/profile");

        profile.Columns.Single(c => c.Name == "Discount").MissingCount.ShouldBe(67);
        profile.QualityIssues.ShouldContain(i => i.Code == "duplicate_rows");
        profile.QualityIssues.ShouldContain(i => i.Code == "inconsistent_categories");
        profile.SampleRows.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Statistics_MatchesAnIndependentCalculationFromTheFile()
    {
        // Computed here straight from the CSV, not through any application code, so the check is
        // against the data rather than against the implementation.
        var expected = File.ReadLines(ApiClientExtensions.SampleSalesPath)
            .Skip(1)
            .Select(line => SplitCsv(line)[8])
            .Select(v => double.Parse(v, CultureInfo.InvariantCulture))
            .ToArray();

        var statistics = await Client.GetDataAsync<ColumnStatisticsDto>($"{Base}/statistics");
        var revenue = statistics.Numeric.Single(c => c.Name == "Revenue").Numeric!;

        revenue.Count.ShouldBe(expected.Length);
        revenue.Mean.ShouldBe(expected.Average(), 0.001);
        revenue.Min.ShouldBe(expected.Min(), 0.001);
        revenue.Max.ShouldBe(expected.Max(), 0.001);
        revenue.Sum.ShouldBe(expected.Sum(), 0.01);
    }

    [Fact]
    public async Task Correlations_IncludeTheMatrixStrongestPairsAndCaveat()
    {
        var correlations = await Client.GetDataAsync<CorrelationDto>($"{Base}/correlations");

        correlations.Columns.ShouldContain("Revenue");
        correlations.Matrix.Count.ShouldBe(correlations.Columns.Count);
        correlations.StrongestPositive.ShouldNotBeEmpty();
        correlations.Caveat.ShouldContain("not causation");
    }

    [Fact]
    public async Task Outliers_ReportRevenueByBothMethods()
    {
        var outliers = await Client.GetDataAsync<OutlierReportDto>($"{Base}/outliers");

        var revenue = outliers.Columns.Single(c => c.ColumnName == "Revenue");
        revenue.IqrOutlierCount.ShouldBeGreaterThan(0);
        revenue.ExampleValues.ShouldContain(v => Math.Abs(v - 14696.66) < 0.01);
        outliers.MethodNote.ShouldContain("IQR");
    }

    [Fact]
    public async Task Charts_ReturnStructuredDefinitionsOnly()
    {
        var charts = await Client.GetDataAsync<ChartCollectionDto>($"{Base}/charts");

        charts.Charts.ShouldNotBeEmpty();
        charts.Charts.Select(c => c.Type).ShouldContain("Heatmap");
        charts.Charts.ShouldAllBe(c => !string.IsNullOrEmpty(c.Rationale));
    }

    [Fact]
    public async Task Charts_CoverEveryColumnPairingTheBriefCallsFor()
    {
        var charts = (await Client.GetDataAsync<ChartCollectionDto>($"{Base}/charts")).Charts;

        // Time + numeric: the measure over time, not just the row count.
        var trend = charts.Single(c => c.Title == "Total Revenue over time");
        trend.Type.ShouldBe("Line");
        trend.Points.Count.ShouldBe(24);

        // Categorical + numeric.
        var byGroup = charts.Single(c => c.Title == "Total Revenue by Category");
        byGroup.Points.Count.ShouldBe(5);
        byGroup.Points.Select(p => p.Y!.Value).ShouldBe(byGroup.Points.Select(p => p.Y!.Value).OrderByDescending(v => v));

        // Numeric + numeric, sampled from the sandbox with real X/Y pairs.
        var scatter = charts.Single(c => c.Type == "Scatter");
        scatter.Points.Count.ShouldBeGreaterThan(100);
        scatter.Points.ShouldAllBe(p => p.X.HasValue && p.Y.HasValue);

        // Single numeric column, and a single categorical column.
        charts.ShouldContain(c => c.Type == "Histogram");
        charts.ShouldContain(c => c.Type == "Bar" || c.Type == "HorizontalBar" || c.Type == "Pie");
    }

    [Fact]
    public async Task Dashboard_CountsTheDataset()
    {
        var dashboard = await Client.GetDataAsync<DashboardDto>("/api/dashboard");

        dashboard.TotalDatasets.ShouldBeGreaterThanOrEqualTo(1);
        dashboard.TotalRows.ShouldBeGreaterThanOrEqualTo(1512);
        dashboard.AiEnabled.ShouldBeFalse();
        dashboard.RecentDatasets.ShouldContain(d => d.Id == _fixture.DatasetId);
    }

    [Fact]
    public async Task Swagger_DocumentsTheApi()
    {
        var response = await Client.GetAsync("/swagger/v1/swagger.json");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var document = await response.Content.ReadAsStringAsync();
        document.ShouldContain("/api/datasets/upload");
        document.ShouldContain("/api/datasets/{datasetId}/chat");
    }

    [Fact]
    public async Task Health_ReportsHealthy()
    {
        var response = await Client.GetAsync("/health");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).ShouldBe("Healthy");
    }

    /// <summary>Splits a CSV line, respecting quoted fields.</summary>
    private static string[] SplitCsv(string line)
    {
        var fields = new List<string>();
        var current = new System.Text.StringBuilder();
        var inQuotes = false;

        foreach (var c in line)
        {
            if (c == '"')
            {
                inQuotes = !inQuotes;
            }
            else if (c == ',' && !inQuotes)
            {
                fields.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        fields.Add(current.ToString());

        return fields.ToArray();
    }
}
