using System.Text.Json;
using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.Models.Ai;

namespace AIDataAnalyst.Application.Ai.Prompts;

/// <summary>
/// The main analysis prompt: turns a computed dataset profile into an executive summary, insights,
/// quality findings, trends and recommendations in one structured response.
/// </summary>
/// <remarks>
/// One call rather than five. The sections reference each other — a recommendation usually follows
/// from a quality finding — and generating them together produces a coherent brief instead of five
/// documents that repeat one another. The focused prompts exist for the retry path, where a smaller
/// response is more likely to parse.
/// </remarks>
public sealed class DatasetAnalysisPrompt : IPromptTemplate<DatasetSummary>
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    public string Name => "dataset_analysis";

    public string SystemPrompt =>
        $"{PromptGuidelines.AnalystRole}\n\n" +
        $"{PromptGuidelines.Grounding}\n\n" +
        $"{PromptGuidelines.CorrelationCaution}\n\n" +
        $"{PromptGuidelines.Voice}\n\n" +
        "TASK\n" +
        "Produce a complete analysis of the dataset profile you are given, with these sections:\n" +
        "- executiveSummary: 3 to 5 sentences. What this dataset contains, its size and period if " +
        "there is a date column, and the two or three things a reader most needs to know.\n" +
        "- keyInsights: 5 to 8 findings. Each must cite a specific figure from the profile. Cover " +
        "distributions, concentration, relationships and coverage — not five variations of one point.\n" +
        "- dataQualityFindings: what is wrong with the data and how much of it is affected. If the " +
        "data is clean, say so in one entry rather than manufacturing problems.\n" +
        "- trends: only if a date column is present. Otherwise return an empty array.\n" +
        "- recommendations: 3 to 5 concrete next steps, each tied to something in the profile. " +
        "Analysis steps and data-collection fixes both count; vague advice does not.\n\n" +
        $"{PromptGuidelines.JsonOnly}\n\n" +
        "SCHEMA\n" +
        "{\n" +
        "  \"executiveSummary\": string,\n" +
        "  \"keyInsights\": [{ \"title\": string, \"detail\": string, \"relatedColumn\": string|null, " +
        "\"category\": \"distribution\"|\"quality\"|\"relationship\"|\"outlier\"|\"coverage\"|\"general\" }],\n" +
        "  \"dataQualityFindings\": [{ \"title\": string, \"detail\": string, \"relatedColumn\": string|null, " +
        "\"category\": \"quality\" }],\n" +
        "  \"trends\": [{ \"title\": string, \"detail\": string, " +
        "\"direction\": \"increasing\"|\"decreasing\"|\"stable\"|\"seasonal\"|\"unclear\", " +
        "\"relatedColumns\": [string] }],\n" +
        "  \"recommendations\": [{ \"title\": string, \"detail\": string, " +
        "\"priority\": \"high\"|\"medium\"|\"low\", \"expectedImpact\": string|null }]\n" +
        "}";

    public string BuildUserPrompt(DatasetSummary input)
    {
        var json = JsonSerializer.Serialize(input, SerializerOptions);

        return
            $"Dataset profile for '{input.FileName}':\n\n" +
            $"{json}\n\n" +
            "Every statistic above was computed from the complete dataset. The sample rows are a " +
            "handful of examples for context only — never generalise from them, and never treat " +
            "them as the whole dataset. Produce the analysis now.";
    }
}
