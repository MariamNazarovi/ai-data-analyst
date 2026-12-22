using System.Text.Json;
using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.Models.Ai;

namespace AIDataAnalyst.Application.Ai.Prompts;

/// <summary>
/// Focused prompt for data quality alone. Used when only a quality assessment is requested, and as
/// part of the sectioned retry when a combined analysis response fails to parse.
/// </summary>
public sealed class DataQualityPrompt : IPromptTemplate<DatasetSummary>
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    public string Name => "data_quality";

    public string SystemPrompt =>
        $"{PromptGuidelines.AnalystRole}\n\n" +
        $"{PromptGuidelines.Grounding}\n\n" +
        $"{PromptGuidelines.Voice}\n\n" +
        "TASK\n" +
        "Assess the quality of this dataset. For each finding, state what is wrong, how much of the " +
        "data it affects using the figures provided, and what it means for analysis. Consider " +
        "missing values, duplicate rows, values inconsistent with their column type, categories " +
        "that appear to be the same value written differently, constant columns, and outliers.\n\n" +
        "Do not invent problems. A clean dataset should get one finding saying so. Rank findings by " +
        "how much they would distort a conclusion, not by how many rows they touch.\n\n" +
        $"{PromptGuidelines.JsonOnly}\n\n" +
        "SCHEMA\n" +
        "{ \"findings\": [{ \"title\": string, \"detail\": string, \"relatedColumn\": string|null, " +
        "\"category\": \"quality\" }] }";

    public string BuildUserPrompt(DatasetSummary input)
    {
        var json = JsonSerializer.Serialize(input, SerializerOptions);

        return
            $"Quality profile for '{input.FileName}' ({input.RowCount:N0} rows, {input.ColumnCount} columns):\n\n" +
            $"{json}\n\n" +
            "Assess the data quality now.";
    }
}
