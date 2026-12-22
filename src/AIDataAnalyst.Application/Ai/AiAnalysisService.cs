using System.Diagnostics;
using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.Ai.Contracts;
using AIDataAnalyst.Application.Ai.Prompts;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Profiling;
using AIDataAnalyst.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Application.Ai;

/// <summary>
/// Produces the narrative analysis of a dataset, degrading through progressively simpler strategies
/// rather than failing.
/// </summary>
/// <remarks>
/// <para>
/// Three attempts, in order. First one combined call, which produces the most coherent brief.
/// If the response cannot be parsed, three smaller focused calls, because a short response is far
/// more likely to come back as well-formed JSON than a long one. If that also fails, the
/// deterministic generator writes the analysis from the profile.
/// </para>
/// <para>
/// The user always gets an analysis, and always gets told which path produced it. Silently
/// substituting one for the other would be the wrong trade: a reader deciding how much to trust a
/// paragraph needs to know whether a model wrote it.
/// </para>
/// </remarks>
public sealed class AiAnalysisService : IAiAnalysisService
{
    private readonly IChatCompletionClient _client;
    private readonly IStructuredResponseParser _parser;
    private readonly IHeuristicInsightGenerator _heuristics;
    private readonly DatasetSummaryBuilder _summaryBuilder;
    private readonly DatasetAnalysisPrompt _analysisPrompt;
    private readonly InsightGenerationPrompt _insightPrompt;
    private readonly DataQualityPrompt _qualityPrompt;
    private readonly RecommendationPrompt _recommendationPrompt;
    private readonly AiOptions _options;
    private readonly ILogger<AiAnalysisService> _logger;

    public AiAnalysisService(
        IChatCompletionClient client,
        IStructuredResponseParser parser,
        IHeuristicInsightGenerator heuristics,
        DatasetSummaryBuilder summaryBuilder,
        DatasetAnalysisPrompt analysisPrompt,
        InsightGenerationPrompt insightPrompt,
        DataQualityPrompt qualityPrompt,
        RecommendationPrompt recommendationPrompt,
        IOptions<AiOptions> options,
        ILogger<AiAnalysisService> logger)
    {
        _client = client;
        _parser = parser;
        _heuristics = heuristics;
        _summaryBuilder = summaryBuilder;
        _analysisPrompt = analysisPrompt;
        _insightPrompt = insightPrompt;
        _qualityPrompt = qualityPrompt;
        _recommendationPrompt = recommendationPrompt;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<DatasetAnalysisResult> AnalyseAsync(
        DatasetProfile profile,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        var baseline = _heuristics.Generate(profile, fileName);

        if (!_client.IsConfigured)
        {
            baseline.FallbackReason =
                "No language model is configured, so this analysis was produced by the built-in statistical " +
                "generator. Set an API key to enable model-written analysis.";

            return baseline;
        }

        var summary = _summaryBuilder.Build(profile, fileName);
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var combined = await TryCombinedAnalysisAsync(summary, cancellationToken);

            if (combined is not null)
            {
                _logger.LogInformation(
                    "Model analysis completed for {FileName} in {ElapsedMs}ms via the combined prompt.",
                    fileName,
                    stopwatch.ElapsedMilliseconds);

                return Merge(combined, baseline);
            }

            var sectioned = await TrySectionedAnalysisAsync(summary, cancellationToken);

            if (sectioned is not null)
            {
                _logger.LogInformation(
                    "Model analysis completed for {FileName} in {ElapsedMs}ms via sectioned prompts after the " +
                    "combined response failed to parse.",
                    fileName,
                    stopwatch.ElapsedMilliseconds);

                return Merge(sectioned, baseline);
            }

            baseline.FallbackReason =
                "The language model returned a response that could not be read as structured analysis, so the " +
                "built-in statistical generator produced this instead.";

            _logger.LogWarning(
                "Falling back to the deterministic generator for {FileName}: no prompt produced parseable output.",
                fileName);

            return baseline;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Analysis is a feature, not the request. A provider outage degrades it; it does not
            // fail the user's call.
            _logger.LogWarning(
                ex,
                "Language model call failed for {FileName} after {ElapsedMs}ms; using the deterministic generator.",
                fileName,
                stopwatch.ElapsedMilliseconds);

            baseline.FallbackReason =
                $"The language model could not be reached ({ex.Message}), so the built-in statistical generator " +
                "produced this analysis.";

            return baseline;
        }
    }

    private async Task<DatasetAnalysisResult?> TryCombinedAnalysisAsync(
        DatasetSummary summary,
        CancellationToken cancellationToken)
    {
        var response = await CompleteAsync(
            _analysisPrompt.SystemPrompt,
            _analysisPrompt.BuildUserPrompt(summary),
            _analysisPrompt.Name,
            cancellationToken);

        var parsed = _parser.Parse<AnalysisResponseContract>(response.Content);

        if (parsed.IsFailure || parsed.Value is null)
        {
            return null;
        }

        var contract = parsed.Value;

        // A response that parses but says nothing is as useless as one that does not parse.
        if (string.IsNullOrWhiteSpace(contract.ExecutiveSummary) && contract.KeyInsights.Count == 0)
        {
            return null;
        }

        return new DatasetAnalysisResult
        {
            ExecutiveSummary = contract.ExecutiveSummary?.Trim() ?? string.Empty,
            KeyInsights = MapInsights(contract.KeyInsights),
            DataQualityFindings = MapInsights(contract.DataQualityFindings),
            Trends = MapTrends(contract.Trends),
            Recommendations = MapRecommendations(contract.Recommendations),
            GeneratedBy = InsightGenerator.LanguageModel,
            Model = response.Model,
            GeneratedAt = DateTimeOffset.UtcNow
        };
    }

    /// <summary>
    /// Falls back to three smaller prompts. Shorter completions are markedly more reliable to parse,
    /// so a model that cannot manage the combined schema often handles these without trouble.
    /// </summary>
    private async Task<DatasetAnalysisResult?> TrySectionedAnalysisAsync(
        DatasetSummary summary,
        CancellationToken cancellationToken)
    {
        var insightsResponse = await CompleteAsync(
            _insightPrompt.SystemPrompt,
            _insightPrompt.BuildUserPrompt(summary),
            _insightPrompt.Name,
            cancellationToken);

        var insights = _parser.Parse<InsightsResponseContract>(insightsResponse.Content);

        if (insights.IsFailure || insights.Value is null || insights.Value.Insights.Count == 0)
        {
            return null;
        }

        var qualityTask = CompleteAndParseAsync<QualityResponseContract>(
            _qualityPrompt.SystemPrompt,
            _qualityPrompt.BuildUserPrompt(summary),
            _qualityPrompt.Name,
            cancellationToken);

        var recommendationTask = CompleteAndParseAsync<RecommendationsResponseContract>(
            _recommendationPrompt.SystemPrompt,
            _recommendationPrompt.BuildUserPrompt(summary),
            _recommendationPrompt.Name,
            cancellationToken);

        await Task.WhenAll(qualityTask, recommendationTask);

        var quality = await qualityTask;
        var recommendations = await recommendationTask;

        return new DatasetAnalysisResult
        {
            ExecutiveSummary = insights.Value.ExecutiveSummary?.Trim() ?? string.Empty,
            KeyInsights = MapInsights(insights.Value.Insights),
            DataQualityFindings = quality is null
                ? Array.Empty<Insight>()
                : MapInsights(quality.Findings),
            Trends = Array.Empty<TrendFinding>(),
            Recommendations = recommendations is null
                ? Array.Empty<Recommendation>()
                : MapRecommendations(recommendations.Recommendations),
            GeneratedBy = InsightGenerator.LanguageModel,
            Model = insightsResponse.Model,
            GeneratedAt = DateTimeOffset.UtcNow
        };
    }

    /// <summary>
    /// Fills gaps in a model response from the deterministic baseline, so a partial answer still
    /// produces a complete report rather than blank sections in the UI.
    /// </summary>
    private static DatasetAnalysisResult Merge(DatasetAnalysisResult model, DatasetAnalysisResult baseline)
    {
        if (string.IsNullOrWhiteSpace(model.ExecutiveSummary))
        {
            model.ExecutiveSummary = baseline.ExecutiveSummary;
        }

        if (model.KeyInsights.Count == 0)
        {
            model.KeyInsights = baseline.KeyInsights;
        }

        if (model.DataQualityFindings.Count == 0)
        {
            model.DataQualityFindings = baseline.DataQualityFindings;
        }

        // Trends are only meaningful when the data has a time dimension. If the model returned
        // none, the baseline knows whether that is because there is nothing to say.
        if (model.Trends.Count == 0)
        {
            model.Trends = baseline.Trends;
        }

        if (model.Recommendations.Count == 0)
        {
            model.Recommendations = baseline.Recommendations;
        }

        return model;
    }

    private async Task<T?> CompleteAndParseAsync<T>(
        string systemPrompt,
        string userPrompt,
        string operation,
        CancellationToken cancellationToken) where T : class
    {
        try
        {
            var response = await CompleteAsync(systemPrompt, userPrompt, operation, cancellationToken);
            var parsed = _parser.Parse<T>(response.Content);

            return parsed.IsSuccess ? parsed.Value : null;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Optional prompt {Operation} failed; its section will be filled from the baseline.", operation);
            return null;
        }
    }

    private Task<ChatCompletionResponse> CompleteAsync(
        string systemPrompt,
        string userPrompt,
        string operation,
        CancellationToken cancellationToken) =>
        _client.CompleteAsync(
            new ChatCompletionRequest
            {
                Messages = new[]
                {
                    ChatCompletionMessage.System(systemPrompt),
                    ChatCompletionMessage.User(userPrompt)
                },
                Temperature = _options.Temperature,
                MaxOutputTokens = _options.MaxOutputTokens,
                RequireJsonOutput = true,
                Operation = operation
            },
            cancellationToken);

    private static IReadOnlyList<Insight> MapInsights(IEnumerable<InsightContract> contracts) =>
        contracts
            .Where(c => !string.IsNullOrWhiteSpace(c.Title) || !string.IsNullOrWhiteSpace(c.Detail))
            .Select(c => new Insight
            {
                Title = c.Title?.Trim() ?? "Insight",
                Detail = c.Detail?.Trim() ?? string.Empty,
                RelatedColumn = string.IsNullOrWhiteSpace(c.RelatedColumn) ? null : c.RelatedColumn.Trim(),
                Category = NormaliseCategory(c.Category)
            })
            .ToArray();

    private static IReadOnlyList<TrendFinding> MapTrends(IEnumerable<TrendContract> contracts) =>
        contracts
            .Where(c => !string.IsNullOrWhiteSpace(c.Title) || !string.IsNullOrWhiteSpace(c.Detail))
            .Select(c => new TrendFinding
            {
                Title = c.Title?.Trim() ?? "Trend",
                Detail = c.Detail?.Trim() ?? string.Empty,
                Direction = NormaliseDirection(c.Direction),
                RelatedColumns = c.RelatedColumns.Where(v => !string.IsNullOrWhiteSpace(v)).ToArray()
            })
            .ToArray();

    private static IReadOnlyList<Recommendation> MapRecommendations(IEnumerable<RecommendationContract> contracts) =>
        contracts
            .Where(c => !string.IsNullOrWhiteSpace(c.Title) || !string.IsNullOrWhiteSpace(c.Detail))
            .Select(c => new Recommendation
            {
                Title = c.Title?.Trim() ?? "Recommendation",
                Detail = c.Detail?.Trim() ?? string.Empty,
                Priority = NormalisePriority(c.Priority),
                ExpectedImpact = string.IsNullOrWhiteSpace(c.ExpectedImpact) ? null : c.ExpectedImpact.Trim()
            })
            .ToArray();

    /// <summary>
    /// Maps free-text enum-ish fields onto the closed sets the frontend switches on, so an
    /// unexpected value renders as a neutral default instead of an unstyled tag.
    /// </summary>
    private static string NormaliseCategory(string? category) => category?.Trim().ToLowerInvariant() switch
    {
        "distribution" => "distribution",
        "quality" => "quality",
        "relationship" or "correlation" => "relationship",
        "outlier" or "outliers" or "anomaly" => "outlier",
        "coverage" or "completeness" => "coverage",
        _ => "general"
    };

    private static string NormaliseDirection(string? direction) => direction?.Trim().ToLowerInvariant() switch
    {
        "increasing" or "rising" or "up" or "upward" => "increasing",
        "decreasing" or "falling" or "down" or "downward" => "decreasing",
        "stable" or "flat" or "steady" => "stable",
        "seasonal" or "cyclical" => "seasonal",
        _ => "unclear"
    };

    private static string NormalisePriority(string? priority) => priority?.Trim().ToLowerInvariant() switch
    {
        "high" or "critical" or "urgent" => "high",
        "low" or "minor" => "low",
        _ => "medium"
    };
}
