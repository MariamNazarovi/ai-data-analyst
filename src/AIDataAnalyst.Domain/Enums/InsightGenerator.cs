namespace AIDataAnalyst.Domain.Enums;

/// <summary>
/// Records which engine produced a piece of narrative. Persisted so the UI can be honest about
/// whether the user is reading model output or the deterministic fallback.
/// </summary>
public enum InsightGenerator
{
    /// <summary>Produced by the configured large language model.</summary>
    LanguageModel = 0,

    /// <summary>Produced by the built-in rule-based generator (no model configured, or the model failed).</summary>
    Heuristic = 1
}
