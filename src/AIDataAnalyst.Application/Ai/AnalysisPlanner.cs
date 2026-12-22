using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.Ai.Contracts;
using AIDataAnalyst.Application.Ai.Prompts;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Query;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Application.Ai;

/// <summary>
/// Turns a question into an analysis plan, using the language model when one is available and the
/// keyword planner when it is not.
/// </summary>
/// <remarks>
/// The model is used for what it is good at — reading an ambiguous sentence and deciding it means
/// "group by region, sum revenue, take the top five". It is not used for arithmetic, and its plan
/// is checked against the real schema before anything runs. A plan naming a column that does not
/// exist is caught by the compiler's validation, not executed and explained away.
/// </remarks>
public sealed class AnalysisPlanner : IAnalysisPlanner
{
    /// <summary>Turns of history included as model context. Enough for follow-ups, bounded for cost.</summary>
    private const int MaxHistoryMessages = 6;

    private readonly IChatCompletionClient _client;
    private readonly IStructuredResponseParser _parser;
    private readonly HeuristicQuestionPlanner _heuristicPlanner;
    private readonly NaturalLanguageQueryPrompt _prompt;
    private readonly AiOptions _options;
    private readonly ILogger<AnalysisPlanner> _logger;

    public AnalysisPlanner(
        IChatCompletionClient client,
        IStructuredResponseParser parser,
        HeuristicQuestionPlanner heuristicPlanner,
        NaturalLanguageQueryPrompt prompt,
        IOptions<AiOptions> options,
        ILogger<AnalysisPlanner> logger)
    {
        _client = client;
        _parser = parser;
        _heuristicPlanner = heuristicPlanner;
        _prompt = prompt;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<PlanningOutcome> PlanAsync(
        string question,
        DatasetSchema schema,
        IReadOnlyList<ChatCompletionMessage>? history = null,
        CancellationToken cancellationToken = default)
    {
        if (!_client.IsConfigured)
        {
            return new PlanningOutcome(
                _heuristicPlanner.Plan(question, schema),
                CameFromModel: false,
                "No language model is configured, so the question was matched using keyword rules.");
        }

        try
        {
            var messages = BuildMessages(question, schema, history);

            var response = await _client.CompleteAsync(
                new ChatCompletionRequest
                {
                    Messages = messages,
                    // Planning is a classification task. Any creativity here is a defect.
                    Temperature = 0d,
                    MaxOutputTokens = 600,
                    RequireJsonOutput = true,
                    Operation = _prompt.Name
                },
                cancellationToken);

            var parsed = _parser.Parse<PlanResponseContract>(response.Content);

            if (parsed.IsFailure || parsed.Value is null)
            {
                _logger.LogWarning("Planner response could not be parsed; falling back to keyword matching.");

                return new PlanningOutcome(
                    _heuristicPlanner.Plan(question, schema),
                    CameFromModel: false,
                    "The language model returned a plan that could not be read, so keyword rules were used instead.",
                    response.PromptTokens,
                    response.CompletionTokens);
            }

            return new PlanningOutcome(
                MapPlan(parsed.Value),
                CameFromModel: true,
                FallbackReason: null,
                response.PromptTokens,
                response.CompletionTokens);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Planner call failed; falling back to keyword matching.");

            return new PlanningOutcome(
                _heuristicPlanner.Plan(question, schema),
                CameFromModel: false,
                $"The language model could not be reached ({ex.Message}), so keyword rules were used instead.");
        }
    }

    private IReadOnlyList<ChatCompletionMessage> BuildMessages(
        string question,
        DatasetSchema schema,
        IReadOnlyList<ChatCompletionMessage>? history)
    {
        var messages = new List<ChatCompletionMessage>
        {
            ChatCompletionMessage.System(_prompt.SystemPrompt)
        };

        // Prior turns let a follow-up like "and for the north region?" resolve against the last
        // question. Only the tail is included: the whole thread would grow the prompt without bound.
        if (history is { Count: > 0 })
        {
            messages.AddRange(history.TakeLast(MaxHistoryMessages));
        }

        messages.Add(ChatCompletionMessage.User(_prompt.BuildUserPrompt(new QueryPlanningInput(question, schema))));

        return messages;
    }

    private static AnalysisPlan MapPlan(PlanResponseContract contract)
    {
        var plan = new AnalysisPlan
        {
            Intent = NormaliseIntent(contract.Intent),
            Aggregation = Trim(contract.Aggregation),
            TargetColumn = Trim(contract.TargetColumn),
            GroupByColumn = Trim(contract.GroupByColumn),
            OrderByColumn = Trim(contract.OrderByColumn),
            Descending = contract.Descending ?? true,
            Limit = contract.Limit is > 0 ? contract.Limit : null,
            TimeColumn = Trim(contract.TimeColumn),
            TimeGranularity = Trim(contract.TimeGranularity),
            Interpretation = Trim(contract.Interpretation),
            UnsupportedReason = Trim(contract.UnsupportedReason)
        };

        foreach (var filter in contract.Filters)
        {
            if (string.IsNullOrWhiteSpace(filter.Column) || string.IsNullOrWhiteSpace(filter.Operator))
            {
                continue;
            }

            plan.Filters.Add(new PlanFilter
            {
                Column = filter.Column.Trim(),
                Operator = filter.Operator.Trim().ToLowerInvariant(),
                Value = filter.Value?.Trim()
            });
        }

        return plan;
    }

    /// <summary>
    /// Maps the returned intent onto the closed set. An unrecognised value becomes
    /// <c>unsupported</c> rather than being passed through to the compiler.
    /// </summary>
    private static string NormaliseIntent(string? intent)
    {
        var trimmed = intent?.Trim().ToLowerInvariant();

        if (string.IsNullOrEmpty(trimmed))
        {
            return PlanIntents.Unsupported;
        }

        return PlanIntents.All.Contains(trimmed) ? trimmed : PlanIntents.Unsupported;
    }

    private static string? Trim(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
