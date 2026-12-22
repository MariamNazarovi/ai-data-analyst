using System.Text.Json;
using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.Models.Ai;

namespace AIDataAnalyst.Application.Ai.Prompts;

/// <summary>
/// Focused prompt for recommendations alone, used by the sectioned retry path.
/// </summary>
public sealed class RecommendationPrompt : IPromptTemplate<DatasetSummary>
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    public string Name => "recommendation";

    public string SystemPrompt =>
        $"{PromptGuidelines.AnalystRole}\n\n" +
        $"{PromptGuidelines.Grounding}\n\n" +
        $"{PromptGuidelines.Voice}\n\n" +
        "TASK\n" +
        "Recommend 3 to 5 next steps, each anchored to something specific in the profile.\n\n" +
        "Good recommendations name the column or figure that prompted them and say what the reader " +
        "would learn or fix by acting. Two kinds are useful here: analysis worth doing next, and " +
        "data collection worth correcting. Advice that would apply to any dataset is not a " +
        "recommendation — leave it out. Set priority by the cost of ignoring the item.\n\n" +
        $"{PromptGuidelines.JsonOnly}\n\n" +
        "SCHEMA\n" +
        "{ \"recommendations\": [{ \"title\": string, \"detail\": string, " +
        "\"priority\": \"high\"|\"medium\"|\"low\", \"expectedImpact\": string|null }] }";

    public string BuildUserPrompt(DatasetSummary input)
    {
        var json = JsonSerializer.Serialize(input, SerializerOptions);

        return $"Dataset profile for '{input.FileName}':\n\n{json}\n\nProduce the recommendations now.";
    }
}
