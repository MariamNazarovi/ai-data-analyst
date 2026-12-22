using System.Text.Json;
using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.Common;
using Microsoft.Extensions.Logging;

namespace AIDataAnalyst.Application.Ai;

/// <summary>
/// Extracts and deserialises the JSON out of a model response.
/// </summary>
/// <remarks>
/// Models return JSON with a preamble, inside a markdown fence, with a trailing apology, or with the
/// object nested under a wrapper key — sometimes all in the same week, from the same model, for the
/// same prompt. Treating that as an exception makes the application brittle for a reason that has
/// nothing to do with the user's data, so recovery happens here and failure is a
/// <see cref="Result{T}"/> the caller handles by falling back.
/// </remarks>
public sealed class StructuredResponseParser : IStructuredResponseParser
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString
    };

    private readonly ILogger<StructuredResponseParser> _logger;

    public StructuredResponseParser(ILogger<StructuredResponseParser> logger)
    {
        _logger = logger;
    }

    public Result<T> Parse<T>(string? rawContent) where T : class
    {
        if (string.IsNullOrWhiteSpace(rawContent))
        {
            return Result<T>.Failure("The model returned an empty response.");
        }

        var json = ExtractJson(rawContent);

        if (json is null)
        {
            _logger.LogWarning(
                "Model response for {ResponseType} contained no JSON object ({Length} characters).",
                typeof(T).Name,
                rawContent.Length);

            return Result<T>.Failure("The model response did not contain a JSON object.");
        }

        try
        {
            var value = JsonSerializer.Deserialize<T>(json, Options);

            return value is null
                ? Result<T>.Failure("The model response deserialised to null.")
                : Result<T>.Success(value);
        }
        catch (JsonException ex)
        {
            // Logged at warning, not error: a bad response is handled, not a fault. The message is
            // included but the raw content is not, since it may echo the user's data.
            _logger.LogWarning(
                "Failed to deserialise model response into {ResponseType}: {Reason}",
                typeof(T).Name,
                ex.Message);

            return Result<T>.Failure($"The model response was not valid JSON: {ex.Message}");
        }
    }

    /// <summary>
    /// Finds the first complete JSON object or array in a response, tracking string literals and
    /// escapes so that a brace inside a quoted value does not terminate the scan early.
    /// </summary>
    public string? ExtractJson(string? rawContent)
    {
        if (string.IsNullOrWhiteSpace(rawContent))
        {
            return null;
        }

        var content = StripCodeFence(rawContent.Trim());
        var start = content.IndexOfAny(new[] { '{', '[' });

        if (start < 0)
        {
            return null;
        }

        var opening = content[start];
        var closing = opening == '{' ? '}' : ']';

        var depth = 0;
        var inString = false;
        var escaped = false;

        for (var i = start; i < content.Length; i++)
        {
            var c = content[i];

            if (escaped)
            {
                escaped = false;
                continue;
            }

            if (c == '\\' && inString)
            {
                escaped = true;
                continue;
            }

            if (c == '"')
            {
                inString = !inString;
                continue;
            }

            if (inString)
            {
                continue;
            }

            if (c == opening)
            {
                depth++;
            }
            else if (c == closing)
            {
                depth--;

                if (depth == 0)
                {
                    return content[start..(i + 1)];
                }
            }
        }

        // Unbalanced: the model was cut off mid-object by an output token limit.
        return null;
    }

    /// <summary>Removes a surrounding markdown code fence, with or without a language tag.</summary>
    private static string StripCodeFence(string content)
    {
        if (!content.StartsWith("```", StringComparison.Ordinal))
        {
            return content;
        }

        var firstNewline = content.IndexOf('\n');

        if (firstNewline < 0)
        {
            return content;
        }

        var body = content[(firstNewline + 1)..];
        var closingFence = body.LastIndexOf("```", StringComparison.Ordinal);

        return closingFence < 0 ? body : body[..closingFence];
    }
}
