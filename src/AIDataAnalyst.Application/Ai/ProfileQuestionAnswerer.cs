using System.Globalization;
using System.Text;
using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.DataProcessing.Statistics;
using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Profiling;
using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Application.Ai;

/// <summary>
/// Answers questions about correlations, outliers, data quality and schema directly from the stored
/// profile.
/// </summary>
/// <remarks>
/// <para>
/// These four question types are answered without a language model at all. They are asking about
/// statistics that have already been computed, so routing them through a model would add latency,
/// cost, and a chance of drift, in exchange for nothing — the numbers are the answer, and the
/// wording around them is a template a person can read and verify once.
/// </para>
/// <para>
/// The remaining question types do involve a model, but only to phrase results that came out of the
/// dataset moments earlier.
/// </para>
/// </remarks>
public sealed class ProfileQuestionAnswerer : IProfileQuestionAnswerer
{
    public string? Answer(AnalysisPlan plan, DatasetProfile profile) => plan.Intent switch
    {
        PlanIntents.Correlation => AnswerCorrelation(profile),
        PlanIntents.Outliers => AnswerOutliers(profile),
        PlanIntents.Quality => AnswerQuality(profile),
        PlanIntents.Schema => AnswerSchema(profile),
        _ => null
    };

    private static string AnswerCorrelation(DatasetProfile profile)
    {
        var pairs = profile.Correlations.AllPairs;

        if (profile.Correlations.IsEmpty || pairs.Count == 0)
        {
            var numericCount = profile.Columns.Count(c => c.Role == ColumnRole.Numeric);

            return numericCount < 2
                ? $"Correlations need at least two numeric columns, and this dataset has {numericCount}."
                : "No correlations could be computed — the numeric columns have too few rows where both values " +
                  "are present.";
        }

        var builder = new StringBuilder();
        var notable = pairs.Where(p => Math.Abs(p.Coefficient) >= 0.3).Take(5).ToArray();

        if (notable.Length == 0)
        {
            builder.Append(CultureInfo.InvariantCulture,
                $"No meaningful correlations were found across {profile.Correlations.Columns.Count} numeric columns. ");
            builder.Append(CultureInfo.InvariantCulture,
                $"The strongest is between {pairs[0].ColumnA} and {pairs[0].ColumnB} at r = {pairs[0].Coefficient:0.###}, ");
            builder.Append("which is negligible. ");
        }
        else
        {
            builder.Append("The strongest relationships between numeric columns are:\n\n");

            foreach (var pair in notable)
            {
                builder.Append(CultureInfo.InvariantCulture,
                    $"• {pair.ColumnA} and {pair.ColumnB}: r = {pair.Coefficient:0.###} ");
                builder.Append(CultureInfo.InvariantCulture,
                    $"({pair.Strength} {pair.Direction}, computed over {pair.SampleSize:N0} rows)\n");
            }

            builder.Append('\n');
        }

        builder.Append(CorrelationAnalyzer.Caveat);

        return builder.ToString();
    }

    private static string AnswerOutliers(DatasetProfile profile)
    {
        var withOutliers = profile.Outliers
            .Where(o => o.IqrOutlierCount > 0 || o.ZScoreOutlierCount > 0)
            .OrderByDescending(o => o.IqrOutlierPercentage)
            .ToArray();

        if (profile.Outliers.Count == 0)
        {
            return "There are no numeric columns in this dataset, so no outlier detection was performed.";
        }

        if (withOutliers.Length == 0)
        {
            return
                $"No outliers were detected in any of the {profile.Outliers.Count} numeric column(s). " +
                "Both the interquartile-range test and the z-score test were applied.";
        }

        var builder = new StringBuilder();

        builder.Append(CultureInfo.InvariantCulture,
            $"{withOutliers.Length} of {profile.Outliers.Count} numeric column(s) contain outliers:\n\n");

        foreach (var outlier in withOutliers.Take(6))
        {
            builder.Append(CultureInfo.InvariantCulture,
                $"• {outlier.ColumnName}: {outlier.IqrOutlierCount:N0} value(s) outside the interquartile fences " +
                $"[{Format(outlier.LowerFence)}, {Format(outlier.UpperFence)}] — {outlier.IqrOutlierPercentage:0.##}% " +
                $"of {outlier.EvaluatedCount:N0} values. The z-score test at {outlier.ZScoreThreshold:0.#} flags " +
                $"{outlier.ZScoreOutlierCount:N0}.");

            if (outlier.ExampleValues.Count > 0)
            {
                builder.Append(CultureInfo.InvariantCulture,
                    $" Most extreme: {string.Join(", ", outlier.ExampleValues.Take(3).Select(Format))}.");
            }

            builder.Append('\n');
        }

        builder.Append(
            "\nThe two methods disagree by design: interquartile fences are robust but flag more points in skewed " +
            "data, while the z-score test assumes a roughly normal distribution. An outlier is not automatically an " +
            "error — check these rows before excluding any.");

        return builder.ToString();
    }

    private static string AnswerQuality(DatasetProfile profile)
    {
        var builder = new StringBuilder();

        builder.Append(CultureInfo.InvariantCulture,
            $"Data quality scores {profile.QualityScore:0.#} out of 100. ");

        if (profile.MissingCells == 0)
        {
            builder.Append("There are no missing values");
        }
        else
        {
            builder.Append(CultureInfo.InvariantCulture,
                $"{profile.MissingCells:N0} of {profile.TotalCells:N0} cells are missing ({profile.MissingPercentage:0.##}%)");
        }

        if (profile.DuplicateRowCount == 0)
        {
            builder.Append(" and no duplicate rows.\n\n");
        }
        else
        {
            builder.Append(CultureInfo.InvariantCulture,
                $", and {profile.DuplicateRowCount:N0} rows ({profile.DuplicateRowPercentage:0.##}%) are exact duplicates.\n\n");
        }

        if (profile.QualityIssues.Count == 0)
        {
            builder.Append(
                "No quality issues were detected. The checks cover completeness, duplicate rows, type consistency, " +
                "inconsistent category spellings and outliers — they do not verify that the values are correct.");

            return builder.ToString();
        }

        var critical = profile.QualityIssues.Count(i => i.Severity == DataQualitySeverity.Critical);
        var warnings = profile.QualityIssues.Count(i => i.Severity == DataQualitySeverity.Warning);

        builder.Append(CultureInfo.InvariantCulture,
            $"{profile.QualityIssues.Count} issue(s) were found ({critical} critical, {warnings} warning):\n\n");

        foreach (var issue in profile.QualityIssues.Take(8))
        {
            builder.Append(CultureInfo.InvariantCulture,
                $"• [{issue.Severity}] {issue.Title}. {issue.Description} {issue.SuggestedFix}\n");
        }

        builder.Append("\nThe original file is never modified — these are suggestions for your own pipeline.");

        return builder.ToString();
    }

    private static string AnswerSchema(DatasetProfile profile)
    {
        var builder = new StringBuilder();

        builder.Append(CultureInfo.InvariantCulture,
            $"This dataset has {profile.RowCount:N0} rows and {profile.ColumnCount} columns");

        var composition = new List<string>();

        if (profile.NumericColumnCount > 0)
        {
            composition.Add(FormattableString.Invariant($"{profile.NumericColumnCount} numeric"));
        }

        if (profile.CategoricalColumnCount > 0)
        {
            composition.Add(FormattableString.Invariant($"{profile.CategoricalColumnCount} categorical"));
        }

        if (profile.TemporalColumnCount > 0)
        {
            composition.Add(FormattableString.Invariant($"{profile.TemporalColumnCount} date"));
        }

        if (profile.TextColumnCount + profile.IdentifierColumnCount > 0)
        {
            composition.Add(FormattableString.Invariant(
                $"{profile.TextColumnCount + profile.IdentifierColumnCount} text or identifier"));
        }

        builder.Append(composition.Count > 0 ? $" ({string.Join(", ", composition)}):\n\n" : ":\n\n");

        foreach (var column in profile.Columns.Take(30))
        {
            builder.Append(CultureInfo.InvariantCulture, $"• {column.Name} — {DescribeRole(column.Role)}");

            if (column.Numeric is { Count: > 0 } numeric)
            {
                builder.Append(CultureInfo.InvariantCulture,
                    $", {Format(numeric.Min)} to {Format(numeric.Max)}, mean {Format(numeric.Mean)}");
            }
            else if (column.Temporal is { } temporal)
            {
                builder.Append(CultureInfo.InvariantCulture,
                    $", {temporal.Min:yyyy-MM-dd} to {temporal.Max:yyyy-MM-dd}");
            }
            else if (column.Categorical is { UniqueCount: > 0 } categorical)
            {
                builder.Append(CultureInfo.InvariantCulture, $", {categorical.UniqueCount:N0} distinct value(s)");

                if (categorical.Mode is not null)
                {
                    builder.Append(CultureInfo.InvariantCulture, $", most common '{categorical.Mode}'");
                }
            }

            if (column.MissingCount > 0)
            {
                builder.Append(CultureInfo.InvariantCulture, $", {column.MissingPercentage:0.##}% missing");
            }

            builder.Append('\n');
        }

        if (profile.Columns.Count > 30)
        {
            builder.Append(CultureInfo.InvariantCulture, $"\n… and {profile.Columns.Count - 30} more column(s).");
        }

        return builder.ToString();
    }

    private static string DescribeRole(ColumnRole role) => role switch
    {
        ColumnRole.Numeric => "numeric",
        ColumnRole.Categorical => "categorical",
        ColumnRole.Temporal => "date",
        ColumnRole.Boolean => "true/false",
        ColumnRole.Identifier => "identifier",
        ColumnRole.FreeText => "free text",
        _ => "empty"
    };

    private static string Format(double value)
    {
        var magnitude = Math.Abs(value);

        return magnitude switch
        {
            >= 1_000_000 => value.ToString("N0", CultureInfo.InvariantCulture),
            >= 1_000 => value.ToString("N1", CultureInfo.InvariantCulture),
            >= 1 => value.ToString("0.##", CultureInfo.InvariantCulture),
            _ => value.ToString("0.####", CultureInfo.InvariantCulture)
        };
    }
}
