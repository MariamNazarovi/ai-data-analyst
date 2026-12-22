using AIDataAnalyst.Application.Abstractions.Ai;

namespace AIDataAnalyst.Application.Ai.Prompts;

/// <summary>
/// Explains a SQL statement in plain language, including statements the user wrote themselves.
/// </summary>
public sealed class SqlExplanationPrompt : IPromptTemplate<SqlExplanationInput>
{
    public string Name => "sql_explanation";

    public string SystemPrompt =>
        "You explain SQL queries to someone who understands their data but not SQL syntax.\n\n" +
        "- Two to four sentences. Say what the query selects, how it filters, how it groups and how " +
        "it orders — in that order, skipping whatever the query does not do.\n" +
        "- Name real columns rather than describing them abstractly.\n" +
        "- If a result is provided, describe its shape in one clause. Quote figures only if they " +
        "appear in the result; never compute one.\n" +
        "- Mention a genuine subtlety if there is one: rows excluded by a NULL check, a LIMIT " +
        "hiding rows, a join changing row counts.\n" +
        "- No preamble, no markdown, no restating the SQL line by line.\n\n" +
        "Respond with plain prose.";

    public string BuildUserPrompt(SqlExplanationInput input)
    {
        var result = input.Result is null
            ? "(the query has not been run)"
            : $"{input.Result.RowCount} row(s):\n{input.Result.ToCompactText(10)}";

        return
            (string.IsNullOrWhiteSpace(input.Question)
                ? string.Empty
                : $"QUESTION\n{input.Question}\n\n") +
            $"SQL\n{input.Sql}\n\n" +
            $"RESULT\n{result}\n\n" +
            "Explain the query.";
    }
}
