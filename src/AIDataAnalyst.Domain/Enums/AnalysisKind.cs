namespace AIDataAnalyst.Domain.Enums;

/// <summary>The kind of AI-assisted analysis stored against a dataset.</summary>
public enum AnalysisKind
{
    /// <summary>Full narrative analysis: summary, insights, quality, trends, recommendations.</summary>
    FullAnalysis = 0,

    /// <summary>Data-quality assessment only.</summary>
    DataQuality = 1,

    /// <summary>Chart recommendations only.</summary>
    ChartRecommendation = 2
}
