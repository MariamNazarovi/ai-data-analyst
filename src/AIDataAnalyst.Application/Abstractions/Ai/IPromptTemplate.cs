namespace AIDataAnalyst.Application.Abstractions.Ai;

/// <summary>
/// A named, self-contained prompt.
/// </summary>
/// <remarks>
/// Prompts live in their own types rather than inline in services for the same reasons SQL does not
/// belong in controllers: they are long, they change for reasons unrelated to the code around them,
/// they need reviewing on their own terms, and they are worth testing. Each template owns its
/// system message and knows how to render a user message from typed input.
/// </remarks>
public interface IPromptTemplate<in TInput>
{
    /// <summary>Stable name, used in logs so a call can be traced back to the prompt that made it.</summary>
    string Name { get; }

    /// <summary>Role, task and output contract. Constant for the lifetime of the template.</summary>
    string SystemPrompt { get; }

    string BuildUserPrompt(TInput input);
}
