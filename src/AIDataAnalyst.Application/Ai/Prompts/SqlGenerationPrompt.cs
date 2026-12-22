using AIDataAnalyst.Application.Abstractions.Ai;

namespace AIDataAnalyst.Application.Ai.Prompts;

/// <summary>
/// Generates a SQL SELECT from a question.
/// </summary>
/// <remarks>
/// The prompt states the safety rules, but does not rely on them being followed: whatever comes
/// back goes through the safety validator and runs against a read-only single-table sandbox. Telling
/// the model the constraints simply means fewer statements get refused for reasons it could have
/// avoided.
/// </remarks>
public sealed class SqlGenerationPrompt : IPromptTemplate<SqlGenerationInput>
{
    public string Name => "sql_generation";

    public string SystemPrompt =>
        "You write SQLite SELECT statements to answer questions about a single table.\n\n" +
        "CONSTRAINTS — a statement breaking any of these will be refused before it runs:\n" +
        "- Exactly one statement. No semicolon, no second query.\n" +
        "- SELECT only, or a WITH clause ending in a SELECT. Never INSERT, UPDATE, DELETE, DROP, " +
        "ALTER, CREATE, ATTACH or PRAGMA.\n" +
        "- No comments of any kind.\n" +
        "- Query only the table named below. No other table exists.\n" +
        "- Standard SQL functions only. No load_extension, readfile or writefile.\n" +
        "- Include a LIMIT unless the query already returns a single aggregate row.\n\n" +
        "WRITING GOOD SQL HERE\n" +
        "- Use the exact column names from the schema, double-quoted.\n" +
        "- Alias computed columns to something readable: AS total_revenue, not AS x.\n" +
        "- Exclude NULLs from aggregates where it changes the meaning of the answer.\n" +
        "- Date columns are stored as ISO-8601 text, so strftime and string comparison both work.\n" +
        "- Prefer the simplest query that answers the question.\n\n" +
        $"{PromptGuidelines.JsonOnly}\n\n" +
        "SCHEMA\n" +
        "{ \"sql\": string, \"explanation\": string }\n\n" +
        "explanation is two or three sentences of plain language describing what the query does, " +
        "for a reader who does not read SQL.";

    public string BuildUserPrompt(SqlGenerationInput input) =>
        $"TABLE SCHEMA\n{input.Schema.ToPromptText()}\n\n" +
        $"QUESTION\n{input.Question}\n\n" +
        "Write the query.";
}
