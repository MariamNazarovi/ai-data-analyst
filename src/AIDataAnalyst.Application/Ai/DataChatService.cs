using System.Diagnostics;
using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.Abstractions.Sandbox;
using AIDataAnalyst.Application.Ai.Prompts;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Query;
using AIDataAnalyst.Application.Services;
using AIDataAnalyst.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Application.Ai;

/// <summary>
/// Answers a question about a dataset by computing the answer and then explaining it.
/// </summary>
/// <remarks>
/// <para>
/// The pipeline, in order:
/// </para>
/// <list type="number">
/// <item>The question and the real schema go to the planner, which returns a structured plan.</item>
/// <item>The plan is validated against that schema. An invalid plan stops here with an explanation.</item>
/// <item>Questions about quality, correlations, outliers or schema are answered from the stored
/// profile, with no model involved at all.</item>
/// <item>Everything else is compiled to parameterised SQL and executed against the read-only
/// dataset sandbox.</item>
/// <item>The real result is handed to the model, which writes prose around it.</item>
/// </list>
/// <para>
/// The model appears at step 1 and step 5, and never in between. It decides what the user meant and
/// how to say the answer; the database decides what the answer is. A model that hallucinates here
/// produces a plan that fails validation or a sentence about numbers it was handed — not a fabricated
/// figure, because it is never asked to supply one.
/// </para>
/// </remarks>
public sealed class DataChatService : IDataChatService
{
    private readonly IAnalysisPlanner _planner;
    private readonly IAnalysisPlanCompiler _compiler;
    private readonly IDatasetSandboxReader _sandbox;
    private readonly IDatasetProfileReader _profiles;
    private readonly IProfileQuestionAnswerer _profileAnswerer;
    private readonly IChatCompletionClient _client;
    private readonly AnswerCompositionPrompt _prompt;
    private readonly QueryResultNarrator _narrator;
    private readonly AiOptions _options;
    private readonly ILogger<DataChatService> _logger;

    public DataChatService(
        IAnalysisPlanner planner,
        IAnalysisPlanCompiler compiler,
        IDatasetSandboxReader sandbox,
        IDatasetProfileReader profiles,
        IProfileQuestionAnswerer profileAnswerer,
        IChatCompletionClient client,
        AnswerCompositionPrompt prompt,
        QueryResultNarrator narrator,
        IOptions<AiOptions> options,
        ILogger<DataChatService> logger)
    {
        _planner = planner;
        _compiler = compiler;
        _sandbox = sandbox;
        _profiles = profiles;
        _profileAnswerer = profileAnswerer;
        _client = client;
        _prompt = prompt;
        _narrator = narrator;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<ChatAnswer> AskAsync(
        Guid datasetId,
        string question,
        IReadOnlyList<ChatCompletionMessage>? history = null,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();

        var schema = await _sandbox.GetSchemaAsync(datasetId, cancellationToken);
        var planning = await _planner.PlanAsync(question, schema, history, cancellationToken);
        var plan = planning.Plan;

        _logger.LogInformation(
            "Chat question on dataset {DatasetId} planned as intent {Intent} (from model: {FromModel}).",
            datasetId,
            plan.Intent,
            planning.CameFromModel);

        if (plan.Intent == PlanIntents.Unsupported)
        {
            return Unanswerable(plan, planning, stopwatch,
                plan.UnsupportedReason
                ?? "That question cannot be answered from this dataset.");
        }

        var validation = _compiler.Validate(plan, schema);

        if (!validation.IsValid)
        {
            // The plan was well-formed but does not fit the data. Saying exactly why is far more
            // useful than a generic failure, and it teaches the user what this dataset can answer.
            return Unanswerable(plan, planning, stopwatch, validation.Error!);
        }

        if (!PlanIntents.RequireQuery.Contains(plan.Intent))
        {
            return await AnswerFromProfileAsync(datasetId, plan, planning, stopwatch, cancellationToken);
        }

        var compiled = _compiler.Compile(plan, schema);

        var result = await _sandbox.ExecuteQueryAsync(
            datasetId,
            compiled.Sql,
            compiled.Parameters,
            cancellationToken);

        var (answer, generatedBy, fallbackReason) = await ComposeAnswerAsync(
            question,
            plan,
            compiled.Description,
            result,
            cancellationToken);

        stopwatch.Stop();

        return new ChatAnswer
        {
            Answer = answer,
            Plan = plan,
            ExecutedSql = result.Sql,
            Result = result,
            GeneratedBy = generatedBy,
            Model = generatedBy == InsightGenerator.LanguageModel ? _client.ModelName : null,
            DurationMs = stopwatch.ElapsedMilliseconds,
            FallbackReason = fallbackReason ?? planning.FallbackReason
        };
    }

    /// <summary>
    /// Answers from the stored profile. No model is involved: the statistics were computed at upload
    /// time and the wording is a reviewed template, which is both faster and more trustworthy than
    /// asking a model to restate numbers it was just given.
    /// </summary>
    private async Task<ChatAnswer> AnswerFromProfileAsync(
        Guid datasetId,
        AnalysisPlan plan,
        PlanningOutcome planning,
        Stopwatch stopwatch,
        CancellationToken cancellationToken)
    {
        var profile = await _profiles.GetProfileAsync(datasetId, cancellationToken);
        var answer = _profileAnswerer.Answer(plan, profile);

        stopwatch.Stop();

        return new ChatAnswer
        {
            Answer = answer ?? "That question could not be answered from the stored profile.",
            Plan = plan,
            GeneratedBy = InsightGenerator.Heuristic,
            DurationMs = stopwatch.ElapsedMilliseconds,
            FallbackReason = planning.FallbackReason
        };
    }

    private async Task<(string Answer, InsightGenerator GeneratedBy, string? FallbackReason)> ComposeAnswerAsync(
        string question,
        AnalysisPlan plan,
        string queryDescription,
        QueryResult result,
        CancellationToken cancellationToken)
    {
        if (!_client.IsConfigured)
        {
            return (_narrator.Narrate(plan, queryDescription, result), InsightGenerator.Heuristic, null);
        }

        try
        {
            var input = new AnswerCompositionInput(question, plan, queryDescription, result);

            var response = await _client.CompleteAsync(
                new ChatCompletionRequest
                {
                    Messages = new[]
                    {
                        ChatCompletionMessage.System(_prompt.SystemPrompt),
                        ChatCompletionMessage.User(_prompt.BuildUserPrompt(input))
                    },
                    Temperature = _options.Temperature,
                    MaxOutputTokens = 500,
                    RequireJsonOutput = false,
                    Operation = _prompt.Name
                },
                cancellationToken);

            var content = response.Content.Trim();

            return string.IsNullOrWhiteSpace(content)
                ? (_narrator.Narrate(plan, queryDescription, result), InsightGenerator.Heuristic,
                    "The language model returned an empty answer, so the result was described directly.")
                : (content, InsightGenerator.LanguageModel, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // The query already succeeded. Losing the model is a loss of phrasing, not of the answer.
            _logger.LogWarning(ex, "Answer composition failed; describing the query result directly.");

            return (
                _narrator.Narrate(plan, queryDescription, result),
                InsightGenerator.Heuristic,
                $"The language model could not be reached ({ex.Message}), so the result was described directly.");
        }
    }

    private static ChatAnswer Unanswerable(
        AnalysisPlan plan,
        PlanningOutcome planning,
        Stopwatch stopwatch,
        string reason)
    {
        stopwatch.Stop();

        return new ChatAnswer
        {
            Answer = reason,
            Plan = plan,
            GeneratedBy = InsightGenerator.Heuristic,
            DurationMs = stopwatch.ElapsedMilliseconds,
            FallbackReason = planning.FallbackReason
        };
    }
}
