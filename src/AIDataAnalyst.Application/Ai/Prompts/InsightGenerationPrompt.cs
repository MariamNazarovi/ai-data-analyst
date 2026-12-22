using System.Text.Json;
using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.Models.Ai;

namespace AIDataAnalyst.Application.Ai.Prompts;

/// <summary>
/// Focused prompt for insights alone, used by the sectioned retry path when the combined analysis
/// response cannot be parsed.
/// </summary>
public sealed class InsightGenerationPrompt : IPromptTemplate<DatasetSummary>
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    public string Name => "insight_generation";

    public string SystemPrompt =>
        $"{PromptGuidelines.AnalystRole}\n\n" +
        $"{PromptGuidelines.Grounding}\n\n" +
        $"{PromptGuidelines.CorrelationCaution}\n\n" +
        $"{PromptGuidelines.Voice}\n\n" +
        "TASK\n" +
        "Produce 5 to 8 insights about this dataset, plus a 3 to 5 sentence executive summary.\n\n" +
        "Each insight must cite a specific figure from the profile and say why it matters. Cover " +
        "different ground: how values are distributed, where they concentrate, how columns relate, " +
        "and where coverage is thin. Do not restate the row and column counts as an insight — that " +
        "belongs in the summary.\n\n" +
        $"{PromptGuidelines.JsonOnly}\n\n" +
        "SCHEMA\n" +
        "{ \"executiveSummary\": string, \"insights\": [{ \"title\": string, \"detail\": string, " +
        "\"relatedColumn\": string|null, " +
        "\"category\": \"distribution\"|\"quality\"|\"relationship\"|\"outlier\"|\"coverage\"|\"general\" }] }";

    public string BuildUserPrompt(DatasetSummary input)
    {
        var json = JsonSerializer.Serialize(input, SerializerOptions);

        return $"Dataset profile for '{input.FileName}':\n\n{json}\n\nProduce the summary and insights now.";
    }
}
