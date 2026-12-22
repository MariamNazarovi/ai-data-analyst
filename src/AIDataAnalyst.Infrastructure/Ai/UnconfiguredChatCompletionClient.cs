using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Domain.Exceptions;

namespace AIDataAnalyst.Infrastructure.Ai;

/// <summary>
/// The client used when no language model is configured.
/// </summary>
/// <remarks>
/// <para>
/// A null object rather than a null reference. Registering this means every consumer gets a working
/// <see cref="IChatCompletionClient"/> and decides what to do by reading
/// <see cref="IsConfigured"/> — which they already have to do, because a configured provider can
/// still be down. There is no separate "AI disabled" code path to keep in step with the real one.
/// </para>
/// <para>
/// It is what makes the project runnable with no API key: profiling, statistics, charts, quality
/// checks, SQL execution and the deterministic chat path all work, and the UI says plainly that
/// model-written narrative is unavailable.
/// </para>
/// </remarks>
public sealed class UnconfiguredChatCompletionClient : IChatCompletionClient
{
    public bool IsConfigured => false;

    public string ModelName => "none";

    public Task<ChatCompletionResponse> CompleteAsync(
        ChatCompletionRequest request,
        CancellationToken cancellationToken = default) =>
        throw new AiServiceException(
            "No language model is configured. Set the AI__ApiKey environment variable to enable model-written " +
            "analysis. Statistics, charts, data quality checks and SQL all work without one.");
}
