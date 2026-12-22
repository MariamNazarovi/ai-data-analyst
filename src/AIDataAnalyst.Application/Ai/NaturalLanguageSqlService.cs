using System.Diagnostics;
using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.Abstractions.Sandbox;
using AIDataAnalyst.Application.Ai.Contracts;
using AIDataAnalyst.Application.Ai.Prompts;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Query;
using AIDataAnalyst.Domain.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Application.Ai;

/// <summary>
/// Generates SQL from a question, validates it, runs it against the dataset sandbox and explains it.
/// </summary>
/// <remarks>
/// The more permissive sibling of the chat pipeline. Chat constrains the model to a fixed plan
/// shape; here it writes real SQL, which is more expressive and correspondingly riskier — so every
/// statement, whether written by the model or typed by the user, goes through the same safety
/// validator and runs on the same read-only single-table connection. A refused query is shown to
/// the user with the rule that refused it, which makes the boundary legible rather than mysterious.
/// </remarks>
public sealed class NaturalLanguageSqlService : INaturalLanguageSqlService
{
    private readonly IChatCompletionClient _client;
    private readonly IStructuredResponseParser _parser;
    private readonly ISqlSafetyValidator _validator;
    private readonly IDatasetSandboxReader _sandbox;
    private readonly SqlGenerationPrompt _generationPrompt;
    private readonly SqlExplanationPrompt _explanationPrompt;
    private readonly AiOptions _options;
    private readonly ILogger<NaturalLanguageSqlService> _logger;

    public NaturalLanguageSqlService(
        IChatCompletionClient client,
        IStructuredResponseParser parser,
        ISqlSafetyValidator validator,
        IDatasetSandboxReader sandbox,
        SqlGenerationPrompt generationPrompt,
        SqlExplanationPrompt explanationPrompt,
        IOptions<AiOptions> options,
        ILogger<NaturalLanguageSqlService> logger)
    {
        _client = client;
        _parser = parser;
        _validator = validator;
        _sandbox = sandbox;
        _generationPrompt = generationPrompt;
        _explanationPrompt = explanationPrompt;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<SqlGenerationResult> GenerateAndExecuteAsync(
        Guid datasetId,
        string question,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();

        if (!_client.IsConfigured)
        {
            throw new AiServiceException(
                "SQL generation requires a language model, and none is configured. You can still write a query " +
                "yourself and run it, or use the chat, which works without a model.");
        }

        var schema = await _sandbox.GetSchemaAsync(datasetId, cancellationToken);
        var generated = await GenerateSqlAsync(question, schema, cancellationToken);

        if (generated is null)
        {
            stopwatch.Stop();

            return new SqlGenerationResult
            {
                Question = question,
                GeneratedSql = string.Empty,
                IsValid = false,
                ValidationError = "The language model did not return a usable SQL statement.",
                Explanation = string.Empty,
                DurationMs = stopwatch.ElapsedMilliseconds
            };
        }

        return await ValidateExecuteAndExplainAsync(
            datasetId,
            question,
            generated.Sql,
            generated.Explanation,
            schema,
            stopwatch,
            cancellationToken);
    }

    public async Task<SqlGenerationResult> ExecuteUserSqlAsync(
        Guid datasetId,
        string sql,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var schema = await _sandbox.GetSchemaAsync(datasetId, cancellationToken);

        return await ValidateExecuteAndExplainAsync(
            datasetId,
            question: string.Empty,
            sql,
            modelExplanation: null,
            schema,
            stopwatch,
            cancellationToken);
    }

    /// <summary>
    /// The shared path for model-written and user-written SQL. Both go through the same validator
    /// and the same read-only execution — user-supplied SQL gets no additional trust.
    /// </summary>
    private async Task<SqlGenerationResult> ValidateExecuteAndExplainAsync(
        Guid datasetId,
        string question,
        string sql,
        string? modelExplanation,
        DatasetSchema schema,
        Stopwatch stopwatch,
        CancellationToken cancellationToken)
    {
        var validation = _validator.Validate(sql, schema);

        if (!validation.IsValid)
        {
            stopwatch.Stop();

            _logger.LogInformation(
                "SQL rejected for dataset {DatasetId} by rule {Rule}.",
                datasetId,
                validation.ViolatedRule);

            return new SqlGenerationResult
            {
                Question = question,
                GeneratedSql = sql,
                IsValid = false,
                ValidationError = validation.Error,
                Explanation = modelExplanation ?? string.Empty,
                DurationMs = stopwatch.ElapsedMilliseconds
            };
        }

        QueryResult result;

        try
        {
            result = await _sandbox.ExecuteQueryAsync(
                datasetId,
                validation.NormalisedSql!,
                parameters: null,
                cancellationToken);
        }
        catch (QueryExecutionException ex)
        {
            // A statement can pass validation and still be wrong — a misspelled column, a type
            // mismatch. That is a normal outcome to report back to the user, not a server fault.
            // Anything other than a query failure is a genuine fault and goes to the global handler.
            stopwatch.Stop();

            _logger.LogInformation(
                "Validated SQL failed to execute for dataset {DatasetId}: {Reason}",
                datasetId,
                ex.Message);

            return new SqlGenerationResult
            {
                Question = question,
                GeneratedSql = sql,
                ExecutedSql = validation.NormalisedSql,
                IsValid = false,
                ValidationError = ex.Message,
                Explanation = modelExplanation ?? string.Empty,
                DurationMs = stopwatch.ElapsedMilliseconds
            };
        }

        var explanation = await ExplainAsync(question, validation.NormalisedSql!, result, modelExplanation, cancellationToken);

        stopwatch.Stop();

        return new SqlGenerationResult
        {
            Question = question,
            GeneratedSql = sql,
            ExecutedSql = validation.NormalisedSql,
            IsValid = true,
            Result = result,
            Explanation = explanation,
            DurationMs = stopwatch.ElapsedMilliseconds
        };
    }

    /// <summary>A statement recovered from a model response, with its explanation if one came back.</summary>
    private sealed record GeneratedStatement(string Sql, string? Explanation);

    private async Task<GeneratedStatement?> GenerateSqlAsync(
        string question,
        DatasetSchema schema,
        CancellationToken cancellationToken)
    {
        var response = await _client.CompleteAsync(
            new ChatCompletionRequest
            {
                Messages = new[]
                {
                    ChatCompletionMessage.System(_generationPrompt.SystemPrompt),
                    ChatCompletionMessage.User(
                        _generationPrompt.BuildUserPrompt(new SqlGenerationInput(question, schema)))
                },
                Temperature = 0d,
                MaxOutputTokens = 800,
                RequireJsonOutput = true,
                Operation = _generationPrompt.Name
            },
            cancellationToken);

        var parsed = _parser.Parse<SqlResponseContract>(response.Content);

        if (parsed.IsSuccess && !string.IsNullOrWhiteSpace(parsed.Value?.Sql))
        {
            return new GeneratedStatement(parsed.Value.Sql, parsed.Value.Explanation);
        }

        // Some models ignore the JSON contract and return the bare statement. Recovering from that
        // is cheap and saves the user a pointless failure.
        var content = response.Content.Trim();
        var bareSql = ExtractBareSql(content);

        return bareSql is null ? null : new GeneratedStatement(bareSql, null);
    }

    /// <summary>Recovers a statement returned as raw text or inside a code fence.</summary>
    private static string? ExtractBareSql(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        var text = content;

        if (text.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewline = text.IndexOf('\n');

            if (firstNewline > 0)
            {
                text = text[(firstNewline + 1)..];
            }

            var closing = text.LastIndexOf("```", StringComparison.Ordinal);

            if (closing >= 0)
            {
                text = text[..closing];
            }
        }

        text = text.Trim();

        var selectIndex = text.IndexOf("SELECT", StringComparison.OrdinalIgnoreCase);
        var withIndex = text.IndexOf("WITH", StringComparison.OrdinalIgnoreCase);
        var start = selectIndex >= 0 && withIndex >= 0
            ? Math.Min(selectIndex, withIndex)
            : Math.Max(selectIndex, withIndex);

        return start < 0 ? null : text[start..].Trim();
    }

    private async Task<string> ExplainAsync(
        string question,
        string sql,
        QueryResult result,
        string? modelExplanation,
        CancellationToken cancellationToken)
    {
        // The generation call usually returns an explanation already; a second call would cost
        // tokens to say the same thing.
        if (!string.IsNullOrWhiteSpace(modelExplanation))
        {
            return modelExplanation.Trim();
        }

        if (!_client.IsConfigured)
        {
            return DescribeWithoutModel(sql, result);
        }

        try
        {
            var response = await _client.CompleteAsync(
                new ChatCompletionRequest
                {
                    Messages = new[]
                    {
                        ChatCompletionMessage.System(_explanationPrompt.SystemPrompt),
                        ChatCompletionMessage.User(
                            _explanationPrompt.BuildUserPrompt(new SqlExplanationInput(question, sql, result)))
                    },
                    Temperature = _options.Temperature,
                    MaxOutputTokens = 400,
                    RequireJsonOutput = false,
                    Operation = _explanationPrompt.Name
                },
                cancellationToken);

            var content = response.Content.Trim();

            return string.IsNullOrWhiteSpace(content) ? DescribeWithoutModel(sql, result) : content;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SQL explanation failed; describing the result structurally.");
            return DescribeWithoutModel(sql, result);
        }
    }

    /// <summary>A factual description of the result when no model is available to write one.</summary>
    private static string DescribeWithoutModel(string sql, QueryResult result)
    {
        var columns = string.Join(", ", result.Columns.Select(c => c.Name));

        return
            $"The query returned {result.RowCount:N0} row(s) with {result.Columns.Count} column(s): {columns}." +
            (result.Truncated ? " The result was limited to the maximum number of rows." : string.Empty) +
            $" It completed in {result.DurationMs}ms.";
    }
}
