using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Domain.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Infrastructure.Ai;

/// <summary>
/// Talks to any OpenAI-compatible chat completions API.
/// </summary>
/// <remarks>
/// <para>
/// Written against the wire format rather than a vendor SDK, deliberately. The
/// <c>/v1/chat/completions</c> shape is implemented by OpenAI, Azure OpenAI, OpenRouter, Together,
/// Groq, vLLM and Ollama, so pointing <c>Ai:BaseUrl</c> at any of them is a configuration change
/// with no code change and no new dependency. An SDK would tie the application to one vendor's
/// release cadence for no benefit at this level of use.
/// </para>
/// <para>
/// The API key is read from configuration — in practice an environment variable or user secrets —
/// attached to the request, and never logged. Nothing in this class writes the key, the prompt
/// bodies, or the dataset contents to a log.
/// </para>
/// </remarks>
public sealed class OpenAiChatCompletionClient : IChatCompletionClient
{
    /// <summary>Named client, so its base address and timeout are configured in one place.</summary>
    public const string HttpClientName = "openai";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly AiOptions _options;
    private readonly ILogger<OpenAiChatCompletionClient> _logger;

    public OpenAiChatCompletionClient(
        IHttpClientFactory httpClientFactory,
        IOptions<AiOptions> options,
        ILogger<OpenAiChatCompletionClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _logger = logger;
    }

    public bool IsConfigured => _options.IsConfigured;

    public string ModelName => _options.Model;

    public async Task<ChatCompletionResponse> CompleteAsync(
        ChatCompletionRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
        {
            throw new AiServiceException(
                "No language model is configured. Set the AI__ApiKey environment variable to enable AI features.");
        }

        var stopwatch = Stopwatch.StartNew();
        var payload = BuildPayload(request);

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var response = await SendAsync(payload, cancellationToken);

                stopwatch.Stop();

                _logger.LogInformation(
                    "Model call {Operation} completed in {ElapsedMs}ms using {Model} " +
                    "({PromptTokens} prompt, {CompletionTokens} completion tokens).",
                    request.Operation,
                    stopwatch.ElapsedMilliseconds,
                    response.Model,
                    response.PromptTokens,
                    response.CompletionTokens);

                return response with { DurationMs = stopwatch.ElapsedMilliseconds };
            }
            catch (TransientAiException ex) when (attempt < _options.MaxRetries)
            {
                // Exponential backoff. Rate limits and gateway errors are usually gone within a
                // second or two, and failing the user's request over one is needless.
                var delay = TimeSpan.FromMilliseconds(500 * Math.Pow(2, attempt));

                _logger.LogWarning(
                    "Model call {Operation} failed with a transient error ({Reason}); retrying in {DelayMs}ms " +
                    "(attempt {Attempt} of {MaxAttempts}).",
                    request.Operation,
                    ex.Message,
                    delay.TotalMilliseconds,
                    attempt + 1,
                    _options.MaxRetries + 1);

                await Task.Delay(delay, cancellationToken);
            }
            catch (TransientAiException ex)
            {
                throw new AiServiceException(
                    $"The language model provider is unavailable after {_options.MaxRetries + 1} attempts: {ex.Message}");
            }
        }
    }

    private async Task<ChatCompletionResponse> SendAsync(
        ChatCompletionPayload payload,
        CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient(HttpClientName);

        using var request = new HttpRequestMessage(HttpMethod.Post, "chat/completions")
        {
            Content = JsonContent.Create(payload, options: SerializerOptions)
        };

        // Set per request rather than on the shared client, so a key rotated in configuration takes
        // effect without recycling the handler.
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);

        HttpResponseMessage response;

        try
        {
            response = await client.SendAsync(request, cancellationToken);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TransientAiException($"the request timed out after {_options.TimeoutSeconds}s", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new TransientAiException($"the provider could not be reached ({ex.Message})", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                await ThrowForStatusAsync(response, cancellationToken);
            }

            var body = await response.Content.ReadFromJsonAsync<ChatCompletionApiResponse>(
                           SerializerOptions,
                           cancellationToken)
                       ?? throw new AiServiceException("The language model returned an empty response body.");

            var choice = body.Choices?.FirstOrDefault();

            if (choice?.Message?.Content is null)
            {
                throw new AiServiceException("The language model response contained no message content.");
            }

            return new ChatCompletionResponse
            {
                Content = choice.Message.Content,
                Model = body.Model ?? _options.Model,
                PromptTokens = body.Usage?.PromptTokens ?? 0,
                CompletionTokens = body.Usage?.CompletionTokens ?? 0,
                TruncatedOutput = string.Equals(choice.FinishReason, "length", StringComparison.OrdinalIgnoreCase)
            };
        }
    }

    /// <summary>
    /// Maps a failure response to either a retryable or a permanent error.
    /// </summary>
    /// <remarks>
    /// The distinction matters: retrying a 401 wastes time and retrying a 400 repeats a request the
    /// provider has already rejected on its merits, while not retrying a 429 turns a momentary rate
    /// limit into a user-visible failure. The response body is included in the message because it
    /// explains the refusal; it never contains the API key.
    /// </remarks>
    private static async Task ThrowForStatusAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await ReadTruncatedBodyAsync(response, cancellationToken);

        switch (response.StatusCode)
        {
            case HttpStatusCode.TooManyRequests:
            case HttpStatusCode.RequestTimeout:
            case HttpStatusCode.InternalServerError:
            case HttpStatusCode.BadGateway:
            case HttpStatusCode.ServiceUnavailable:
            case HttpStatusCode.GatewayTimeout:
                throw new TransientAiException($"HTTP {(int)response.StatusCode}: {body}");

            case HttpStatusCode.Unauthorized:
            case HttpStatusCode.Forbidden:
                throw new AiServiceException(
                    "The language model provider rejected the API key. Check the AI__ApiKey environment variable.");

            case HttpStatusCode.NotFound:
                throw new AiServiceException(
                    "The configured model or endpoint was not found. Check AI__Model and AI__BaseUrl.");

            default:
                throw new AiServiceException(
                    $"The language model provider returned HTTP {(int)response.StatusCode}: {body}");
        }
    }

    private static async Task<string> ReadTruncatedBodyAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            return body.Length <= 400 ? body : body[..400] + "…";
        }
        catch (Exception)
        {
            return "(the error body could not be read)";
        }
    }

    private ChatCompletionPayload BuildPayload(ChatCompletionRequest request)
    {
        var payload = new ChatCompletionPayload
        {
            Model = _options.Model,
            Messages = request.Messages
                .Select(m => new ChatMessagePayload { Role = m.Role, Content = m.Content })
                .ToArray(),
            Temperature = request.Temperature ?? _options.Temperature,
            MaxTokens = request.MaxOutputTokens ?? _options.MaxOutputTokens
        };

        // JSON mode is a hint, not a guarantee, and some compatible providers reject the parameter
        // outright — hence the switch. The response parser copes either way.
        if (request.RequireJsonOutput && _options.UseJsonResponseFormat)
        {
            payload.ResponseFormat = new ResponseFormatPayload { Type = "json_object" };
        }

        return payload;
    }

    /// <summary>Marks a failure worth retrying. Internal to this class; callers see the domain type.</summary>
    private sealed class TransientAiException : Exception
    {
        public TransientAiException(string message, Exception? innerException = null)
            : base(message, innerException)
        {
        }
    }

    private sealed class ChatCompletionPayload
    {
        [JsonPropertyName("model")]
        public string Model { get; set; } = string.Empty;

        [JsonPropertyName("messages")]
        public ChatMessagePayload[] Messages { get; set; } = Array.Empty<ChatMessagePayload>();

        [JsonPropertyName("temperature")]
        public double Temperature { get; set; }

        [JsonPropertyName("max_tokens")]
        public int MaxTokens { get; set; }

        [JsonPropertyName("response_format")]
        public ResponseFormatPayload? ResponseFormat { get; set; }
    }

    private sealed class ChatMessagePayload
    {
        [JsonPropertyName("role")]
        public string Role { get; set; } = string.Empty;

        [JsonPropertyName("content")]
        public string Content { get; set; } = string.Empty;
    }

    private sealed class ResponseFormatPayload
    {
        [JsonPropertyName("type")]
        public string Type { get; set; } = "json_object";
    }

    private sealed class ChatCompletionApiResponse
    {
        [JsonPropertyName("model")]
        public string? Model { get; set; }

        [JsonPropertyName("choices")]
        public List<ChoicePayload>? Choices { get; set; }

        [JsonPropertyName("usage")]
        public UsagePayload? Usage { get; set; }
    }

    private sealed class ChoicePayload
    {
        [JsonPropertyName("message")]
        public ChatMessagePayload? Message { get; set; }

        [JsonPropertyName("finish_reason")]
        public string? FinishReason { get; set; }
    }

    private sealed class UsagePayload
    {
        [JsonPropertyName("prompt_tokens")]
        public int PromptTokens { get; set; }

        [JsonPropertyName("completion_tokens")]
        public int CompletionTokens { get; set; }
    }
}
