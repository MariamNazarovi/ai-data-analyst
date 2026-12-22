using AIDataAnalyst.Application.Abstractions.Ai;

namespace AIDataAnalyst.Application.Ai.Prompts;

/// <summary>
/// Turns a question into a structured analysis plan.
/// </summary>
/// <remarks>
/// The model is asked to classify and extract, never to compute. Its entire output is a small JSON
/// object naming an intent, a column and some filters, which is then checked against the real
/// schema before anything executes. That restriction is what makes the chat feature safe to ship:
/// the worst a confused model can do here is produce a plan that fails validation and gets an
/// honest "I could not answer that" in response.
/// </remarks>
public sealed class NaturalLanguageQueryPrompt : IPromptTemplate<QueryPlanningInput>
{
    public string Name => "natural_language_query";

    public string SystemPrompt =>
        "You convert questions about a dataset into a structured query plan. You never compute or " +
        "state a numeric answer — a separate engine runs your plan against the real data and gets " +
        "the actual figures.\n\n" +
        "INTENTS\n" +
        "- aggregate: one aggregate value, optionally per group. \"What is the average revenue?\", " +
        "\"Average revenue by region\"\n" +
        "- top_n: ranked groups. \"Top 10 customers by revenue\", \"Which category sells least?\"\n" +
        "- count: how many rows, or how many distinct values. \"How many orders?\", " +
        "\"How many customers are there?\"\n" +
        "- distribution: the breakdown of one column. \"What is the split by region?\"\n" +
        "- trend: an aggregate over time buckets. \"How did revenue change over the year?\"\n" +
        "- correlation: relationships between numeric columns. \"Which columns are related?\"\n" +
        "- outliers: unusual values. \"Are there any anomalies?\"\n" +
        "- quality: completeness and consistency. \"Are there data problems?\"\n" +
        "- schema: what the dataset contains. \"What columns are there?\"\n" +
        "- sample: example rows. \"Show me some rows where region is North\"\n" +
        "- unsupported: the question cannot be answered from these columns. Set unsupportedReason.\n\n" +
        "RULES\n" +
        "- Use only column names that appear in the schema, spelled exactly as given.\n" +
        "- Choose the aggregation the question implies: \"average\" is avg, \"total\" and \"how much\" " +
        "are sum, \"most\" and \"highest\" are max or a descending top_n, \"typical\" is median.\n" +
        "- avg, sum and median require a numeric column. If the question asks for one of these on a " +
        "text column, return unsupported and explain why.\n" +
        "- For top_n set groupByColumn to the thing being ranked and targetColumn to what it is " +
        "ranked by. \"Top customers by revenue\" groups by customer and aggregates revenue.\n" +
        "- Put every condition in filters. Operators: eq, ne, gt, gte, lt, lte, contains, " +
        "starts_with, is_null, is_not_null.\n" +
        "- Set limit only when the question names a number, or for top_n where 10 is a sensible default.\n" +
        "- correlation, outliers, quality and schema need no columns; they are answered from the " +
        "stored profile.\n" +
        "- Always fill interpretation with one sentence stating how you read the question, so the " +
        "user can tell whether you understood it.\n" +
        "- If the question is ambiguous, choose the most natural reading and say so in " +
        "interpretation. Do not ask a clarifying question.\n\n" +
        $"{PromptGuidelines.JsonOnly}\n\n" +
        "SCHEMA\n" +
        "{\n" +
        "  \"intent\": string,\n" +
        "  \"aggregation\": \"avg\"|\"sum\"|\"min\"|\"max\"|\"count\"|\"count_distinct\"|\"median\"|null,\n" +
        "  \"targetColumn\": string|null,\n" +
        "  \"groupByColumn\": string|null,\n" +
        "  \"filters\": [{ \"column\": string, \"operator\": string, \"value\": string }],\n" +
        "  \"orderByColumn\": string|null,\n" +
        "  \"descending\": boolean,\n" +
        "  \"limit\": number|null,\n" +
        "  \"timeColumn\": string|null,\n" +
        "  \"timeGranularity\": \"day\"|\"week\"|\"month\"|\"quarter\"|\"year\"|null,\n" +
        "  \"interpretation\": string,\n" +
        "  \"unsupportedReason\": string|null\n" +
        "}";

    public string BuildUserPrompt(QueryPlanningInput input)
    {
        var columns = string.Join(
            "\n",
            input.Schema.Columns.Select(c =>
                $"- {c.Name} ({c.Role}, {c.SqlType})" +
                (c.SampleValues.Count > 0 ? $" e.g. {string.Join(", ", c.SampleValues.Take(3))}" : string.Empty)));

        return
            $"COLUMNS ({input.Schema.RowCount:N0} rows)\n{columns}\n\n" +
            $"QUESTION\n{input.Question}\n\n" +
            "Return the plan.";
    }
}
