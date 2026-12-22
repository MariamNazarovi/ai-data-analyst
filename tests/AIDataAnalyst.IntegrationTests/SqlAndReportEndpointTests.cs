using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AIDataAnalyst.Application.Dtos.Analysis;
using AIDataAnalyst.Application.Dtos.Reports;
using AIDataAnalyst.Application.Dtos.Sql;
using AIDataAnalyst.IntegrationTests.Infrastructure;
using Shouldly;

namespace AIDataAnalyst.IntegrationTests;

[Collection(SampleDatasetCollection.Name)]
public class SqlEndpointTests
{
    private readonly SampleDatasetFixture _fixture;
    private HttpClient Client => _fixture.Client;
    private string SqlUrl => $"/api/datasets/{_fixture.DatasetId}/sql";

    public SqlEndpointTests(SampleDatasetFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Schema_ListsTheSandboxTableAndTheSafetyRules()
    {
        var schema = await Client.GetDataAsync<SqlSchemaDto>($"{SqlUrl}/schema");

        schema.TableName.ShouldBe("dataset");
        schema.RowCount.ShouldBe(1512);
        schema.Columns.Single(c => c.Name == "Revenue").SqlType.ShouldBe("REAL");
        schema.SafetyRules.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Execute_RunsAValidQuery()
    {
        var response = await Run("SELECT region, COUNT(*) AS orders FROM dataset GROUP BY region ORDER BY orders DESC");

        response.IsValid.ShouldBeTrue(response.ValidationError);
        response.Result!.Columns.ShouldBe(new[] { "region", "orders" });
        response.Explanation.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Execute_CapsTheNumberOfRowsReturned()
    {
        var response = await Run("SELECT * FROM dataset");

        response.ExecutedSql!.ShouldEndWith("LIMIT 100");
        response.Result!.RowCount.ShouldBe(100);
    }

    [Theory]
    [InlineData("DROP TABLE dataset", "not_a_select")]
    [InlineData("SELECT * FROM dataset; DELETE FROM dataset", "multiple_statements")]
    [InlineData("SELECT * FROM _column_metadata", "unknown_table")]
    [InlineData("SELECT * FROM sqlite_master", "unknown_table")]
    [InlineData("SELECT load_extension('x')", "forbidden_function")]
    public async Task Execute_RefusesUnsafeStatementsAndSaysWhy(string sql, string _)
    {
        var response = await Run(sql);

        response.IsValid.ShouldBeFalse();
        response.ExecutedSql.ShouldBeNull();
        response.Result.ShouldBeNull();
        response.ValidationError.ShouldNotBeNullOrWhiteSpace();

        // Whatever was attempted, the data is untouched.
        var count = await Run("SELECT COUNT(*) AS n FROM dataset");
        ((JsonElement)count.Result!.Rows[0][0]!).GetInt64().ShouldBe(1512);
    }

    [Fact]
    public async Task Execute_ReportsAQueryThatIsSafeButWrong()
    {
        // Valid shape, nonexistent column: a normal mistake, reported rather than treated as a fault.
        var response = await Run("SELECT no_such_column FROM dataset");

        response.IsValid.ShouldBeFalse();
        response.ValidationError!.ShouldContain("no_such_column");
    }

    [Fact]
    public async Task Ask_ExplainsThatGenerationNeedsAModel()
    {
        var response = await Client.PostAsJsonAsync(SqlUrl, new SqlQuestionRequestDto { Question = "top customers" });

        response.StatusCode.ShouldBe(HttpStatusCode.BadGateway);

        var envelope = await response.ReadEnvelopeAsync();
        envelope.ErrorCode.ShouldBe("ai_service_error");
        envelope.Message.ShouldContain("write a query yourself");
    }

    private async Task<SqlQueryResponseDto> Run(string sql) =>
        await Client.PostDataAsync<SqlQueryResponseDto>($"{SqlUrl}/execute", new SqlExecuteRequestDto { Sql = sql });
}

[Collection(SampleDatasetCollection.Name)]
public class AnalysisAndReportEndpointTests
{
    private readonly SampleDatasetFixture _fixture;
    private HttpClient Client => _fixture.Client;
    private string Base => $"/api/datasets/{_fixture.DatasetId}";

    public AnalysisAndReportEndpointTests(SampleDatasetFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Analyse_WorksWithoutAModelAndSaysSo()
    {
        var analysis = await Client.PostDataAsync<AnalysisDto>($"{Base}/analyze", new AnalyseRequestDto());

        analysis.GeneratedBy.ShouldBe("Heuristic");
        analysis.FallbackReason!.ShouldContain("No language model is configured");
        analysis.ExecutiveSummary.ShouldContain("1,512");
        analysis.KeyInsights.ShouldNotBeEmpty();
        analysis.Recommendations.ShouldNotBeEmpty();

        var stored = await Client.GetDataAsync<AnalysisDto>($"{Base}/analysis");
        stored.Id.ShouldBe(analysis.Id);
    }

    [Fact]
    public async Task Analyse_ReturnsTheStoredAnalysisUnlessAskedToRefresh()
    {
        var first = await Client.PostDataAsync<AnalysisDto>($"{Base}/analyze", new AnalyseRequestDto());
        var again = await Client.PostDataAsync<AnalysisDto>($"{Base}/analyze", new AnalyseRequestDto());
        var refreshed = await Client.PostDataAsync<AnalysisDto>(
            $"{Base}/analyze",
            new AnalyseRequestDto { ForceRefresh = true });

        again.Id.ShouldBe(first.Id);
        refreshed.Id.ShouldNotBe(first.Id);
    }

    [Fact]
    public async Task GenerateReport_ProducesADownloadablePdf()
    {
        var report = await Client.PostDataAsync<ReportDto>($"{Base}/generate-report", new ReportRequestDto());

        report.Format.ShouldBe("PDF");
        report.SizeBytes.ShouldBeGreaterThan(5_000);
        report.DownloadUrl.ShouldBe($"{Base}/report");

        var download = await Client.GetAsync(report.DownloadUrl);

        download.StatusCode.ShouldBe(HttpStatusCode.OK);
        download.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        download.Content.Headers.ContentDisposition!.FileName.ShouldNotBeNull();

        var bytes = await download.Content.ReadAsByteArrayAsync();
        System.Text.Encoding.ASCII.GetString(bytes, 0, 5).ShouldBe("%PDF-");
    }
}
