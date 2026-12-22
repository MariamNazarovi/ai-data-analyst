namespace AIDataAnalyst.Application.DataProcessing.Parsing;

/// <summary>
/// Decides which raw cell values count as missing.
/// </summary>
/// <remarks>
/// Real spreadsheets encode "no value" in a dozen ways — blank, <c>NA</c>, <c>N/A</c>, <c>NULL</c>,
/// <c>-</c>, <c>unknown</c>. Treating those as ordinary text quietly corrupts every downstream
/// statistic: a numeric column with 200 cells reading <c>N/A</c> is classified as text, gets no
/// mean, and reports zero missing values. Recognising them explicitly is what makes the missing-data
/// numbers trustworthy.
/// </remarks>
public sealed class MissingValuePolicy
{
    private readonly HashSet<string> _tokens;

    public MissingValuePolicy(IEnumerable<string> tokens)
    {
        _tokens = new HashSet<string>(tokens, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The policy used when no configuration is supplied, chiefly in tests.</summary>
    public static MissingValuePolicy Default { get; } = new(new[]
    {
        "na", "n/a", "#n/a", "null", "nil", "none", "nan", "-", "--", "?", "unknown", "missing"
    });

    public bool IsMissing(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        return _tokens.Contains(value.Trim());
    }

    /// <summary>Returns the trimmed value, or <c>null</c> when it counts as missing.</summary>
    public string? Normalise(string? value) => IsMissing(value) ? null : value!.Trim();
}
