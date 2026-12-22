namespace AIDataAnalyst.Application.Configuration;

/// <summary>
/// Caps applied when building the summary that is sent to the language model.
/// </summary>
/// <remarks>
/// These are a privacy and cost control, not a tuning knob. Lower them to send less of the user's
/// data to a third party; the deterministic analysis is unaffected either way.
/// </remarks>
public sealed class DatasetSummaryOptions
{
    public const string SectionName = "DatasetSummary";

    public int MaxColumns { get; set; } = 40;

    public int MaxSampleRows { get; set; } = 8;

    public int MaxTopValuesPerColumn { get; set; } = 5;

    /// <summary>Characters kept per sampled cell value; longer values are truncated with an ellipsis.</summary>
    public int MaxValueLength { get; set; } = 60;

    public int MaxCorrelations { get; set; } = 8;

    public int MaxOutlierColumns { get; set; } = 8;

    /// <summary>
    /// Upper bound on the serialised summary. If the JSON exceeds this after the caps above, sample
    /// rows are dropped first, then columns, until it fits.
    /// </summary>
    public int MaxSerialisedChars { get; set; } = 24_000;
}
