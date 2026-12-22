namespace AIDataAnalyst.Application.Abstractions.Ai;

/// <summary>
/// The single seam between this application and any language model provider.
/// </summary>
/// <remarks>
/// Nothing above this interface knows what provider is in use, what its wire format looks like, or
/// how it authenticates. Everything the application asks of a model is expressed as a list of
/// messages and answered with text; swapping OpenAI for Azure OpenAI, Anthropic, a local model, or
/// a test double is a change of registration in one file.
/// </remarks>
public interface IChatCompletionClient
{
    /// <summary>
    /// False when no credentials are configured. Callers check this and take their deterministic
    /// path rather than making a call that is certain to fail.
    /// </summary>
    bool IsConfigured { get; }

    /// <summary>Model identifier recorded against analyses for provenance.</summary>
    string ModelName { get; }

    /// <exception cref="Domain.Exceptions.AiServiceException">
    /// The provider was unreachable, rejected the request, or timed out.
    /// </exception>
    Task<ChatCompletionResponse> CompleteAsync(
        ChatCompletionRequest request,
        CancellationToken cancellationToken = default);
}

public sealed class ChatCompletionRequest
{
    public required IReadOnlyList<ChatCompletionMessage> Messages { get; init; }

    public double? Temperature { get; init; }

    public int? MaxOutputTokens { get; init; }

    /// <summary>
    /// Ask the provider to constrain output to JSON. A hint, not a guarantee — callers still parse
    /// defensively, because providers differ in how well they honour it.
    /// </summary>
    public bool RequireJsonOutput { get; init; }

    /// <summary>Short label used in logs and metrics to identify which prompt made the call.</summary>
    public string Operation { get; init; } = "completion";
}

public sealed record ChatCompletionMessage(string Role, string Content)
{
    public const string SystemRole = "system";
    public const string UserRole = "user";
    public const string AssistantRole = "assistant";

    public static ChatCompletionMessage System(string content) => new(SystemRole, content);

    public static ChatCompletionMessage User(string content) => new(UserRole, content);

    public static ChatCompletionMessage Assistant(string content) => new(AssistantRole, content);
}

/// <summary>
/// A model response. Declared as a record so callers can attach measured timing with <c>with</c>
/// rather than rebuilding every field.
/// </summary>
public sealed record ChatCompletionResponse
{
    public string Content { get; init; } = string.Empty;

    public string Model { get; init; } = string.Empty;

    public int PromptTokens { get; init; }

    public int CompletionTokens { get; init; }

    public long DurationMs { get; init; }

    /// <summary>True when the provider stopped because the output token budget ran out.</summary>
    public bool TruncatedOutput { get; init; }
}
