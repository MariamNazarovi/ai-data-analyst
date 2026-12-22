using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.Ai;
using AIDataAnalyst.Application.Ai.Prompts;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.Domain.Exceptions;
using AIDataAnalyst.UnitTests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;

namespace AIDataAnalyst.UnitTests.Ai;

/// <summary>
/// Covers the degradation path: every way the model can fail still produces an analysis, and the
/// result always says which engine wrote it.
/// </summary>
public class AiAnalysisServiceTests
{
    private readonly IChatCompletionClient _client = Substitute.For<IChatCompletionClient>();

    [Fact]
    public async Task AnalyseAsync_UsesTheDeterministicGeneratorWhenNoModelIsConfigured()
    {
        _client.IsConfigured.Returns(false);

        var result = await CreateService().AnalyseAsync(SampleProfile.Value, "sample-sales.csv");

        result.GeneratedBy.ShouldBe(InsightGenerator.Heuristic);
        result.FallbackReason.ShouldNotBeNullOrWhiteSpace();
        result.ExecutiveSummary.ShouldContain("1,512 rows");
        result.KeyInsights.ShouldNotBeEmpty();

        await _client.DidNotReceiveWithAnyArgs().CompleteAsync(default!, default);
    }

    [Fact]
    public async Task AnalyseAsync_UsesTheModelWhenItReturnsValidJson()
    {
        _client.IsConfigured.Returns(true);
        _client.CompleteAsync(Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>())
            .Returns(Response(
                """
                {
                  "executiveSummary": "Revenue is concentrated in Furniture.",
                  "keyInsights": [{ "title": "Furniture leads", "detail": "Detail.", "category": "distribution" }],
                  "dataQualityFindings": [],
                  "trends": [],
                  "recommendations": [{ "title": "Clean regions", "detail": "Normalise case.", "priority": "HIGH" }]
                }
                """));

        var result = await CreateService().AnalyseAsync(SampleProfile.Value, "sample-sales.csv");

        result.GeneratedBy.ShouldBe(InsightGenerator.LanguageModel);
        result.ExecutiveSummary.ShouldBe("Revenue is concentrated in Furniture.");
        result.Recommendations[0].Priority.ShouldBe("high");
        result.FallbackReason.ShouldBeNull();
    }

    [Fact]
    public async Task AnalyseAsync_FillsEmptySectionsFromTheDeterministicBaseline()
    {
        // A partial model answer still produces a complete report rather than blank panels.
        _client.IsConfigured.Returns(true);
        _client.CompleteAsync(Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>())
            .Returns(Response(
                """{ "executiveSummary": "Summary.", "keyInsights": [{ "title": "One", "detail": "x" }] }"""));

        var result = await CreateService().AnalyseAsync(SampleProfile.Value, "sample-sales.csv");

        result.GeneratedBy.ShouldBe(InsightGenerator.LanguageModel);
        result.DataQualityFindings.ShouldNotBeEmpty();
        result.Recommendations.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task AnalyseAsync_RetriesWithSectionedPromptsWhenTheCombinedResponseIsUnreadable()
    {
        _client.IsConfigured.Returns(true);
        _client.CompleteAsync(Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var operation = callInfo.Arg<ChatCompletionRequest>().Operation;

                return operation switch
                {
                    "dataset_analysis" => Response("Sorry, here is some prose and no JSON."),
                    "insight_generation" => Response(
                        """{ "executiveSummary": "From sections.", "insights": [{ "title": "A", "detail": "B" }] }"""),
                    "data_quality" => Response("""{ "findings": [{ "title": "Q", "detail": "D" }] }"""),
                    _ => Response("""{ "recommendations": [{ "title": "R", "detail": "D", "priority": "low" }] }""")
                };
            });

        var result = await CreateService().AnalyseAsync(SampleProfile.Value, "sample-sales.csv");

        result.GeneratedBy.ShouldBe(InsightGenerator.LanguageModel);
        result.ExecutiveSummary.ShouldBe("From sections.");
        result.Recommendations[0].Title.ShouldBe("R");
    }

    [Fact]
    public async Task AnalyseAsync_FallsBackWhenEveryResponseIsUnreadable()
    {
        _client.IsConfigured.Returns(true);
        _client.CompleteAsync(Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>())
            .Returns(Response("not json"));

        var result = await CreateService().AnalyseAsync(SampleProfile.Value, "sample-sales.csv");

        result.GeneratedBy.ShouldBe(InsightGenerator.Heuristic);
        result.FallbackReason!.ShouldContain("could not be read");
    }

    [Fact]
    public async Task AnalyseAsync_FallsBackWhenTheProviderIsUnreachable()
    {
        _client.IsConfigured.Returns(true);
        _client.CompleteAsync(Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new AiServiceException("provider down"));

        var result = await CreateService().AnalyseAsync(SampleProfile.Value, "sample-sales.csv");

        result.GeneratedBy.ShouldBe(InsightGenerator.Heuristic);
        result.FallbackReason!.ShouldContain("provider down");
        result.KeyInsights.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task AnalyseAsync_PropagatesCancellation()
    {
        // Cancellation is the caller asking to stop, not a failure to route around.
        _client.IsConfigured.Returns(true);
        _client.CompleteAsync(Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException());

        await Should.ThrowAsync<OperationCanceledException>(() =>
            CreateService().AnalyseAsync(SampleProfile.Value, "sample-sales.csv"));
    }

    [Fact]
    public async Task AnalyseAsync_AsksForJsonAndSendsABoundedSummaryRatherThanTheDataset()
    {
        ChatCompletionRequest? captured = null;

        _client.IsConfigured.Returns(true);
        _client.CompleteAsync(Arg.Do<ChatCompletionRequest>(r => captured ??= r), Arg.Any<CancellationToken>())
            .Returns(Response("""{ "executiveSummary": "x", "keyInsights": [{ "title": "t", "detail": "d" }] }"""));

        await CreateService().AnalyseAsync(SampleProfile.Value, "sample-sales.csv");

        captured.ShouldNotBeNull();
        captured.RequireJsonOutput.ShouldBeTrue();

        var userPrompt = captured.Messages.Single(m => m.Role == ChatCompletionMessage.UserRole).Content;

        // 1,512 rows of order data would be well over 100 KB. The summary is a small fraction of it,
        // and only a handful of order ids from the sample rows can appear in it.
        userPrompt.Length.ShouldBeLessThan(30_000);
        System.Text.RegularExpressions.Regex.Matches(userPrompt, "ORD-\\d{5}").Count.ShouldBeLessThan(20);
    }

    private AiAnalysisService CreateService()
    {
        var options = Options.Create(new AiOptions { ApiKey = "test", Model = "test-model" });

        return new AiAnalysisService(
            _client,
            new StructuredResponseParser(NullLogger<StructuredResponseParser>.Instance),
            new HeuristicInsightGenerator(),
            new DatasetSummaryBuilder(new DatasetSummaryOptions()),
            new DatasetAnalysisPrompt(),
            new InsightGenerationPrompt(),
            new DataQualityPrompt(),
            new RecommendationPrompt(),
            options,
            NullLogger<AiAnalysisService>.Instance);
    }

    private static Task<ChatCompletionResponse> Response(string content) =>
        Task.FromResult(new ChatCompletionResponse { Content = content, Model = "test-model" });
}
