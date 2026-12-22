using System.Collections.Concurrent;
using AIDataAnalyst.Application.Abstractions.Ai;

namespace AIDataAnalyst.IntegrationTests.Infrastructure;

/// <summary>
/// A language model stand-in that answers each prompt with a scripted response.
/// </summary>
/// <remarks>
/// Responses are keyed by the operation name each prompt template declares, so a test scripts
/// "what the planner returns" and "what the answer composer returns" independently. Every request
/// is recorded, which lets a test assert on what the application actually sent — for instance, that
/// the answer composer was handed the real query result.
/// </remarks>
public sealed class ScriptedChatCompletionClient : IChatCompletionClient
{
    private readonly ConcurrentDictionary<string, Func<ChatCompletionRequest, string>> _responses = new();

    public bool IsConfigured => true;

    public string ModelName => "scripted-model";

    public ConcurrentQueue<ChatCompletionRequest> Requests { get; } = new();

    public ScriptedChatCompletionClient Respond(string operation, string content) =>
        Respond(operation, _ => content);

    public ScriptedChatCompletionClient Respond(string operation, Func<ChatCompletionRequest, string> content)
    {
        _responses[operation] = content;
        return this;
    }

    public Task<ChatCompletionResponse> CompleteAsync(
        ChatCompletionRequest request,
        CancellationToken cancellationToken = default)
    {
        Requests.Enqueue(request);

        if (!_responses.TryGetValue(request.Operation, out var respond))
        {
            throw new InvalidOperationException($"No scripted response for operation '{request.Operation}'.");
        }

        return Task.FromResult(new ChatCompletionResponse
        {
            Content = respond(request),
            Model = ModelName,
            PromptTokens = 100,
            CompletionTokens = 50
        });
    }

    public string LastUserPrompt(string operation) =>
        Requests.Last(r => r.Operation == operation)
            .Messages.Last(m => m.Role == ChatCompletionMessage.UserRole)
            .Content;
}
