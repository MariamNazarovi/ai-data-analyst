using AIDataAnalyst.Application.Abstractions.Ai;

namespace AIDataAnalyst.Application.Ai.Prompts;

/// <summary>
/// Writes the final answer from a query result that has already been computed.
/// </summary>
/// <remarks>
/// This is the last step of the chat pipeline and the only one where the model writes prose the
/// user reads. By the time it runs, the numbers are settled: they came out of the dataset a moment
/// earlier. The model's job is to say what they mean in a sentence or two, which is a task it is
/// genuinely good at — unlike arithmetic over data it cannot see.
/// </remarks>
public sealed class AnswerCompositionPrompt : IPromptTemplate<AnswerCompositionInput>
{
    public string Name => "answer_composition";

    public string SystemPrompt =>
        "You explain the result of a query that has already run against the user's dataset.\n\n" +
        "ABSOLUTE RULE\n" +
        "Every figure in your answer must be copied exactly from the result rows you are given. " +
        "Never calculate anything — not a sum, not a percentage, not a difference, not a rounding. " +
        "If the user asked for something the result does not contain, say what the result does show " +
        "and note what is missing.\n\n" +
        "STYLE\n" +
        "- Lead with the answer. One or two sentences for a single value; up to four when there are " +
        "several rows worth comparing.\n" +
        "- Quote figures as they appear. Add units or a currency symbol only if the column name " +
        "implies one.\n" +
        "- For ranked results, name the top entries and say what separates them.\n" +
        "- Add one short sentence of context only when it is genuinely useful — a concentration, a " +
        "gap, a caveat about missing data.\n" +
        "- No preamble, no bullet lists, no markdown headings, no restating the question.\n" +
        "- If the result is empty, say that no rows matched and suggest what to relax.\n\n" +
        $"{PromptGuidelines.CorrelationCaution}\n\n" +
        "Respond with plain prose. No JSON, no code fences.";

    public string BuildUserPrompt(AnswerCompositionInput input)
    {
        var rows = input.Result.ToCompactText();

        return
            $"QUESTION\n{input.Question}\n\n" +
            $"HOW IT WAS INTERPRETED\n{input.Plan.Interpretation ?? input.QueryDescription}\n\n" +
            $"WHAT WAS COMPUTED\n{input.QueryDescription}\n\n" +
            $"RESULT ({input.Result.RowCount} row(s))\n{rows}\n\n" +
            (input.Result.Truncated
                ? "The result was truncated by a row limit, so say that it shows the first rows only.\n\n"
                : string.Empty) +
            "Write the answer.";
    }
}
