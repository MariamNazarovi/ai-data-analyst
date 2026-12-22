using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AIDataAnalyst.Application.Dtos.Analysis;
using AIDataAnalyst.Application.Dtos.Chat;
using AIDataAnalyst.Application.Dtos.Sql;
using AIDataAnalyst.IntegrationTests.Infrastructure;
using Shouldly;

namespace AIDataAnalyst.IntegrationTests;

/// <summary>
/// The AI features with a (scripted) language model in the loop.
/// </summary>
/// <remarks>
/// The scripted model plays the part of a real one — including a badly behaved one — so these tests
/// exercise the real planner, compiler, sandbox, validator and composer, and check that a model
/// can influence wording but not numbers or the SQL that reaches the database.
/// </remarks>
public class ModelBackedEndpointTests : IAsyncLifetime
{
    private readonly ScriptedChatCompletionClient _model = new();
    private ApiFactory _factory = null!;
    private HttpClient _client = null!;
    private Guid _datasetId;

    public async Task InitializeAsync()
    {
        _factory = new ApiFactory { ChatClient = _model };
        _client = _factory.CreateClient();

        var status = await _client.UploadAndWaitAsync(
            await File.ReadAllBytesAsync(ApiClientExtensions.SampleSalesPath),
            "sample-sales.csv");

        _datasetId = status.Id;
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        _factory.Dispose();

        return Task.CompletedTask;
    }

    [Fact]
    public async Task Chat_RunsTheModelsPlanAndGivesTheComposerTheRealResult()
    {
        _model
            .Respond("natural_language_query",
                """
                {
                  "intent": "top_n",
                  "aggregation": "sum",
                  "targetColumn": "Revenue",
                  "groupByColumn": "Region",
                  "limit": 3,
                  "descending": true,
                  "interpretation": "Ranking regions by total revenue."
                }
                """)
            .Respond("answer_composition", "The top region by revenue is shown in the table.");

        var response = await _client.PostDataAsync<ChatResponseDto>(
            $"/api/datasets/{_datasetId}/chat",
            new ChatRequestDto { Question = "Which regions bring in the most money?" });

        response.GeneratedBy.ShouldBe("LanguageModel");
        response.Interpretation.ShouldBe("Ranking regions by total revenue.");
        response.ExecutedSql!.ShouldContain("SUM(\"revenue\")");
        response.Result!.RowCount.ShouldBe(3);

        // The composer was given the rows the database returned — it did not have to invent them.
        var topTotal = ((JsonElement)response.Result.Rows[0][1]!).GetDouble();
        var composerPrompt = _model.LastUserPrompt("answer_composition");

        composerPrompt.ShouldContain(topTotal.ToString("0.####", CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Chat_RefusesAPlanNamingAColumnThatDoesNotExist()
    {
        // The hallucination case: the model invents a plausible column. Nothing runs, and the user
        // is told why rather than shown a made-up number.
        _model.Respond("natural_language_query",
            """{ "intent": "aggregate", "aggregation": "avg", "targetColumn": "Customer Lifetime Value" }""");

        var response = await _client.PostDataAsync<ChatResponseDto>(
            $"/api/datasets/{_datasetId}/chat",
            new ChatRequestDto { Question = "What is the average CLV?" });

        response.ExecutedSql.ShouldBeNull();
        response.Answer.ShouldContain("Customer Lifetime Value");
        response.Answer.ShouldContain("no column");
    }

    [Fact]
    public async Task Chat_CannotInjectSqlThroughAFilterValue()
    {
        _model
            .Respond("natural_language_query",
                """
                {
                  "intent": "count",
                  "filters": [{ "column": "Region", "operator": "eq", "value": "North'; DROP TABLE dataset; --" }]
                }
                """)
            .Respond("answer_composition", "No rows matched.");

        var response = await _client.PostDataAsync<ChatResponseDto>(
            $"/api/datasets/{_datasetId}/chat",
            new ChatRequestDto { Question = "How many orders in the north?" });

        response.ExecutedSql!.ShouldNotContain("DROP");
        ((JsonElement)response.Result!.Rows[0][0]!).GetInt64().ShouldBe(0);

        // The table is still there: a follow-up count sees every row.
        var preview = await _client.GetDataAsync<AIDataAnalyst.Application.Dtos.Datasets.DataPreviewDto>(
            $"/api/datasets/{_datasetId}/preview?pageSize=1");
        preview.TotalRows.ShouldBe(1512);
    }

    [Fact]
    public async Task Chat_FallsBackToKeywordPlanningWhenThePlanIsUnreadable()
    {
        _model
            .Respond("natural_language_query", "I think you want the average revenue!")
            .Respond("answer_composition", "Here is the average.");

        var response = await _client.PostDataAsync<ChatResponseDto>(
            $"/api/datasets/{_datasetId}/chat",
            new ChatRequestDto { Question = "What is the average revenue?" });

        response.ExecutedSql!.ShouldContain("AVG(\"revenue\")");
        response.FallbackReason!.ShouldContain("keyword rules");
    }

    [Fact]
    public async Task Sql_GeneratesValidatesExecutesAndExplains()
    {
        _model.Respond("sql_generation",
            """
            {
              "sql": "SELECT \"category\", SUM(\"revenue\") AS total_revenue FROM \"dataset\" GROUP BY \"category\" ORDER BY total_revenue DESC",
              "explanation": "Totals revenue per category, largest first."
            }
            """);

        var response = await _client.PostDataAsync<SqlQueryResponseDto>(
            $"/api/datasets/{_datasetId}/sql",
            new SqlQuestionRequestDto { Question = "Revenue by category" });

        response.IsValid.ShouldBeTrue(response.ValidationError);
        response.ExecutedSql!.ShouldEndWith("LIMIT 100");
        response.Result!.RowCount.ShouldBe(5);
        response.Explanation.ShouldBe("Totals revenue per category, largest first.");
    }

    [Fact]
    public async Task Sql_RefusesADestructiveStatementFromTheModel()
    {
        _model.Respond("sql_generation", """{ "sql": "DELETE FROM dataset", "explanation": "Cleans up." }""");

        var response = await _client.PostDataAsync<SqlQueryResponseDto>(
            $"/api/datasets/{_datasetId}/sql",
            new SqlQuestionRequestDto { Question = "Remove all rows" });

        response.IsValid.ShouldBeFalse();
        response.GeneratedSql.ShouldBe("DELETE FROM dataset");
        response.ExecutedSql.ShouldBeNull();
        response.ValidationError!.ShouldContain("SELECT");
    }

    [Fact]
    public async Task Sql_RecoversAStatementReturnedWithoutJson()
    {
        _model
            .Respond("sql_generation", "```sql\nSELECT COUNT(*) AS n FROM dataset\n```")
            .Respond("sql_explanation", "Counts every row.");

        var response = await _client.PostDataAsync<SqlQueryResponseDto>(
            $"/api/datasets/{_datasetId}/sql",
            new SqlQuestionRequestDto { Question = "How many rows?" });

        response.IsValid.ShouldBeTrue();
        ((JsonElement)response.Result!.Rows[0][0]!).GetInt64().ShouldBe(1512);
        response.Explanation.ShouldBe("Counts every row.");
    }

    [Fact]
    public async Task Analyse_UsesTheModelAndRecordsProvenance()
    {
        _model.Respond("dataset_analysis",
            """
            {
              "executiveSummary": "1,512 orders across five categories.",
              "keyInsights": [{ "title": "Furniture dominates revenue", "detail": "Detail.", "category": "distribution" }],
              "dataQualityFindings": [{ "title": "Duplicates", "detail": "12 duplicate rows.", "category": "quality" }],
              "trends": [],
              "recommendations": [{ "title": "Normalise regions", "detail": "Fix case.", "priority": "high" }]
            }
            """);

        var analysis = await _client.PostDataAsync<AnalysisDto>(
            $"/api/datasets/{_datasetId}/analyze",
            new AnalyseRequestDto { ForceRefresh = true });

        analysis.GeneratedBy.ShouldBe("LanguageModel");
        analysis.Model.ShouldBe("scripted-model");
        analysis.ExecutiveSummary.ShouldBe("1,512 orders across five categories.");

        // The prompt carried a bounded summary, not the file.
        var prompt = _model.LastUserPrompt("dataset_analysis");
        prompt.Length.ShouldBeLessThan(30_000);
    }
}
