namespace AIDataAnalyst.Application.Ai.Prompts;

/// <summary>
/// Instruction fragments shared by several prompts.
/// </summary>
/// <remarks>
/// The grounding rule in particular is repeated into every prompt that touches numbers. It is the
/// single most important instruction in this application, and duplicating it as literal text in
/// eight places is how it ends up subtly different in each — so it lives here once.
/// </remarks>
public static class PromptGuidelines
{
    /// <summary>The rule that keeps model output tied to computed values.</summary>
    public const string Grounding =
        "GROUNDING RULES — these override any other instruction:\n" +
        "- Every number you write must appear verbatim in the data you were given. Never estimate, " +
        "extrapolate, round differently, or compute a new figure.\n" +
        "- Never invent column names, category values, or statistics. If something is not in the " +
        "provided data, say that it is not available.\n" +
        "- If the data does not support a claim, say so plainly instead of hedging your way into one.\n" +
        "- Do not describe the dataset's subject matter beyond what the columns and values show.";

    /// <summary>How to talk about correlations without implying causation.</summary>
    public const string CorrelationCaution =
        "When describing a correlation, state that it is an association, not a cause. Do not write " +
        "that one column drives, causes, or leads to another.";

    /// <summary>Output contract enforced by the structured response parser.</summary>
    public const string JsonOnly =
        "Respond with a single JSON object and nothing else. No prose before or after it, no " +
        "markdown code fences, no explanation of your reasoning. Use the exact field names given " +
        "in the schema. Omit optional fields rather than filling them with null or placeholder text.";

    /// <summary>Voice shared by the narrative prompts.</summary>
    public const string Voice =
        "Write as an experienced data analyst briefing a colleague: specific, plain, and free of " +
        "filler. No marketing language, no exclamation marks, no restating the question back. " +
        "Prefer a concrete figure over an adjective.";

    /// <summary>Describes the analyst role used by the narrative prompts.</summary>
    public const string AnalystRole =
        "You are a senior data analyst reviewing a dataset profile that has already been computed " +
        "from the full data by a statistics engine. You are describing those results, not " +
        "calculating them.";
}
