using System.Globalization;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.DataProcessing.Parsing;
using AIDataAnalyst.Application.DataProcessing.Profiling;
using AIDataAnalyst.Application.DataProcessing.Statistics;
using AIDataAnalyst.Application.Models.Profiling;
using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Application.DataProcessing.Quality;

/// <summary>
/// Detects data-quality problems and suggests what to do about each one.
/// </summary>
/// <remarks>
/// Every finding is a suggestion, never an action. The uploaded file is never modified — the user
/// keeps their original data and decides what to change in their own pipeline. A tool that silently
/// imputes medians is a tool whose numbers you cannot reconcile with the source.
/// </remarks>
public sealed class DataQualityAnalyzer
{
    private const double MissingWarningThreshold = 5d;
    private const double MissingCriticalThreshold = 30d;
    private const double OutlierWarningThreshold = 5d;
    private const double DuplicateWarningThreshold = 1d;

    private readonly DataProcessingOptions _options;

    public DataQualityAnalyzer(DataProcessingOptions options)
    {
        _options = options;
    }

    public IReadOnlyList<DataQualityIssue> Analyse(
        IReadOnlyList<ColumnScan> columns,
        IReadOnlyList<OutlierSummary> outliers,
        int rowCount,
        int duplicateRowCount)
    {
        var issues = new List<DataQualityIssue>();

        AddDuplicateRowIssue(issues, rowCount, duplicateRowCount);

        foreach (var column in columns)
        {
            AddMissingValueIssue(issues, column);
            AddEmptyColumnIssue(issues, column);
            AddConstantColumnIssue(issues, column);
            AddUnparseableValueIssue(issues, column);
            AddNumericStoredAsTextIssue(issues, column);
            AddInconsistentCategoryIssue(issues, column);
            AddHighCardinalityIssue(issues, column);
        }

        AddOutlierIssues(issues, outliers);

        return issues
            .OrderByDescending(i => i.Severity)
            .ThenByDescending(i => i.AffectedPercentage)
            .ToArray();
    }

    /// <summary>
    /// A single 0..100 score. Blunt on purpose: it exists to make two datasets comparable at a
    /// glance and to give the dashboard a headline number, not to replace reading the issue list.
    /// </summary>
    public static double CalculateQualityScore(
        double missingPercentage,
        double duplicatePercentage,
        IReadOnlyList<DataQualityIssue> issues)
    {
        var score = 100d;

        score -= Math.Min(40d, missingPercentage * 0.8d);
        score -= Math.Min(20d, duplicatePercentage * 1.5d);
        score -= Math.Min(25d, issues.Count(i => i.Severity == DataQualitySeverity.Critical) * 8d);
        score -= Math.Min(15d, issues.Count(i => i.Severity == DataQualitySeverity.Warning) * 2d);

        return Math.Round(Math.Clamp(score, 0d, 100d), 1);
    }

    private static void AddDuplicateRowIssue(List<DataQualityIssue> issues, int rowCount, int duplicateRowCount)
    {
        if (duplicateRowCount <= 0 || rowCount == 0)
        {
            return;
        }

        var percentage = Math.Round(duplicateRowCount * 100d / rowCount, 2);

        issues.Add(new DataQualityIssue
        {
            Code = "duplicate_rows",
            Severity = percentage >= DuplicateWarningThreshold
                ? DataQualitySeverity.Warning
                : DataQualitySeverity.Info,
            Title = $"{duplicateRowCount:N0} duplicate rows",
            Description =
                $"{duplicateRowCount:N0} rows ({percentage:0.##}%) are exact copies of an earlier row across every column.",
            SuggestedFix =
                "Confirm whether repetition is expected. If each row should be unique, de-duplicate on the natural key; " +
                "if duplicates are legitimate events, add an identifier so they can be told apart.",
            AffectedCount = duplicateRowCount,
            AffectedPercentage = percentage
        });
    }

    private static void AddMissingValueIssue(List<DataQualityIssue> issues, ColumnScan column)
    {
        if (column.MissingCount == 0 || column.DataType == ColumnDataType.Empty)
        {
            return;
        }

        var percentage = column.MissingPercentage;

        if (percentage < 1d)
        {
            return;
        }

        var severity = percentage switch
        {
            >= MissingCriticalThreshold => DataQualitySeverity.Critical,
            >= MissingWarningThreshold => DataQualitySeverity.Warning,
            _ => DataQualitySeverity.Info
        };

        issues.Add(new DataQualityIssue
        {
            Code = "missing_values",
            ColumnName = column.Name,
            Severity = severity,
            Title = $"{column.Name} has {column.MissingCount:N0} missing values",
            Description =
                $"{column.MissingCount:N0} of {column.TotalCount:N0} values ({percentage:0.##}%) are empty or use a " +
                "missing-value marker such as NA or NULL.",
            SuggestedFix = SuggestMissingValueFix(column, percentage),
            AffectedCount = column.MissingCount,
            AffectedPercentage = percentage
        });
    }

    /// <summary>
    /// Picks an imputation suggestion that suits the column, rather than recommending the mean for
    /// everything. Skewed numeric data and heavily-missing columns need different advice.
    /// </summary>
    private static string SuggestMissingValueFix(ColumnScan column, double percentage)
    {
        if (percentage >= MissingCriticalThreshold)
        {
            return
                $"Over {MissingCriticalThreshold:0}% of this column is absent. Imputing this much data invents most of " +
                "the column — consider dropping it, or treating missingness itself as a category, and check whether " +
                "the gaps are systematic rather than random.";
        }

        return column.Role switch
        {
            ColumnRole.Numeric when IsSkewed(column) =>
                "The distribution is skewed, so the mean would be pulled towards the tail. Median imputation is the " +
                "safer default; add a flag column to record which values were imputed.",
            ColumnRole.Numeric =>
                "Mean or median imputation is reasonable for a roughly symmetric column. Add a flag column so " +
                "imputed values can be excluded from later analysis.",
            ColumnRole.Categorical =>
                "Consider an explicit 'Unknown' category rather than the most frequent value, so that absence stays " +
                "visible in group-by results.",
            ColumnRole.Temporal =>
                "Missing dates rarely interpolate well. Check whether the gaps mark records that were never completed.",
            _ =>
                "Decide whether an absent value means 'unknown' or 'not applicable' — the two need different handling."
        };
    }

    private static bool IsSkewed(ColumnScan column)
    {
        var samples = column.NumericSamples;

        if (samples.Count < 3)
        {
            return false;
        }

        var mean = samples.Average();
        var standardDeviation = Math.Sqrt(DescriptiveStatisticsCalculator.Variance(samples, mean));
        var skewness = DescriptiveStatisticsCalculator.Skewness(samples, mean, standardDeviation);

        return Math.Abs(skewness) > 1d;
    }

    private static void AddEmptyColumnIssue(List<DataQualityIssue> issues, ColumnScan column)
    {
        if (column.NonMissingCount > 0)
        {
            return;
        }

        issues.Add(new DataQualityIssue
        {
            Code = "empty_column",
            ColumnName = column.Name,
            Severity = DataQualitySeverity.Warning,
            Title = $"{column.Name} is completely empty",
            Description = "Every value in this column is missing, so it cannot contribute to any analysis.",
            SuggestedFix = "Remove the column, or check whether the export dropped it by mistake.",
            AffectedCount = column.TotalCount,
            AffectedPercentage = 100d
        });
    }

    private static void AddConstantColumnIssue(List<DataQualityIssue> issues, ColumnScan column)
    {
        if (column.UniqueCount != 1 || column.NonMissingCount == 0)
        {
            return;
        }

        var value = column.Values.FirstOrDefault(v => v is not null);

        issues.Add(new DataQualityIssue
        {
            Code = "constant_column",
            ColumnName = column.Name,
            Severity = DataQualitySeverity.Info,
            Title = $"{column.Name} has only one distinct value",
            Description = $"Every non-missing value in this column is the same ('{Truncate(value)}').",
            SuggestedFix =
                "A constant column carries no information for modelling or grouping. Keep it only if it documents " +
                "provenance, such as a source system or a report period.",
            AffectedCount = column.NonMissingCount,
            AffectedPercentage = 100d,
            ExampleValues = value is null ? Array.Empty<string>() : new[] { Truncate(value) }
        });
    }

    private static void AddUnparseableValueIssue(List<DataQualityIssue> issues, ColumnScan column)
    {
        if (column.UnparseableCount == 0)
        {
            return;
        }

        var percentage = column.NonMissingCount == 0
            ? 0
            : Math.Round(column.UnparseableCount * 100d / column.NonMissingCount, 2);

        var (code, title, fix) = column.DataType switch
        {
            ColumnDataType.DateTime => (
                "invalid_dates",
                $"{column.Name} contains {column.UnparseableCount:N0} unparseable dates",
                "Standardise on one date format — ISO 8601 (YYYY-MM-DD) avoids the day/month ambiguity that causes " +
                "most of these — and check for placeholder dates such as 0000-00-00."),
            ColumnDataType.Integer or ColumnDataType.Decimal => (
                "invalid_numbers",
                $"{column.Name} contains {column.UnparseableCount:N0} values that are not valid numbers",
                "Check for stray text, mismatched decimal separators, or units stored in the same cell as the value."),
            ColumnDataType.Boolean => (
                "invalid_booleans",
                $"{column.Name} contains {column.UnparseableCount:N0} values that are not true or false",
                "Standardise on a single pair of tokens for this flag."),
            _ => (
                "unparseable_values",
                $"{column.Name} contains {column.UnparseableCount:N0} values inconsistent with its type",
                "Review the offending values and standardise the format.")
        };

        var examples = CollectUnparseableExamples(column, 5);

        issues.Add(new DataQualityIssue
        {
            Code = code,
            ColumnName = column.Name,
            Severity = percentage >= MissingWarningThreshold
                ? DataQualitySeverity.Warning
                : DataQualitySeverity.Info,
            Title = title,
            Description =
                $"This column was identified as {column.DataType}, but {column.UnparseableCount:N0} values " +
                $"({percentage:0.##}%) could not be read as that type and are excluded from its statistics.",
            SuggestedFix = fix,
            AffectedCount = column.UnparseableCount,
            AffectedPercentage = percentage,
            ExampleValues = examples
        });
    }

    private static IReadOnlyList<string> CollectUnparseableExamples(ColumnScan column, int max)
    {
        var examples = new List<string>(max);

        for (var i = 0; i < column.Values.Length && examples.Count < max; i++)
        {
            var value = column.Values[i];

            if (value is null)
            {
                continue;
            }

            var parsed = column.DataType switch
            {
                ColumnDataType.Integer or ColumnDataType.Decimal => column.NumericValues?[i] is not null,
                ColumnDataType.DateTime => column.DateValues?[i] is not null,
                ColumnDataType.Boolean => column.BooleanValues?[i] is not null,
                _ => true
            };

            if (!parsed && !examples.Contains(value, StringComparer.Ordinal))
            {
                examples.Add(Truncate(value));
            }
        }

        return examples;
    }

    /// <summary>
    /// Flags a text column where most values look numeric. This is what a currency column exported
    /// with mixed formatting looks like, and it silently costs the user every numeric statistic on
    /// that column.
    /// </summary>
    /// <remarks>
    /// Keyed on the physical type, not the role. A messy amount column is usually almost entirely
    /// unique, so it is classified as an identifier — and checking only categorical and free-text
    /// columns would skip exactly the case this check exists for.
    /// </remarks>
    private static void AddNumericStoredAsTextIssue(List<DataQualityIssue> issues, ColumnScan column)
    {
        if (column.DataType != ColumnDataType.Text || column.NonMissingCount < 10)
        {
            return;
        }

        var samples = column.TextSamples;
        var checkCount = Math.Min(samples.Count, 500);
        var numericLike = 0;

        for (var i = 0; i < checkCount; i++)
        {
            if (ValueParser.TryParseNumber(samples[i], out _))
            {
                numericLike++;
            }
        }

        var ratio = checkCount == 0 ? 0 : numericLike / (double)checkCount;

        if (ratio is < 0.6 or >= 0.9)
        {
            return;
        }

        issues.Add(new DataQualityIssue
        {
            Code = "numeric_stored_as_text",
            ColumnName = column.Name,
            Severity = DataQualitySeverity.Warning,
            Title = $"{column.Name} looks numeric but was read as text",
            Description =
                $"About {ratio * 100:0.#}% of the values in this column parse as numbers, but enough do not that it " +
                "was classified as text — so no numeric statistics were produced for it.",
            SuggestedFix =
                "Look for units, currency symbols or thousands separators mixed into the values, and export the " +
                "column as a plain number.",
            AffectedCount = checkCount - numericLike,
            AffectedPercentage = Math.Round((1 - ratio) * 100, 2)
        });
    }

    private void AddInconsistentCategoryIssue(List<DataQualityIssue> issues, ColumnScan column)
    {
        if (column.Role != ColumnRole.Categorical || column.UniqueCount < 2)
        {
            return;
        }

        var distinct = column.TextSamples.Distinct(StringComparer.Ordinal).ToArray();

        if (distinct.Length > _options.MaxCategoricalUniqueValues * 4)
        {
            return;
        }

        var variants = FrequencyAnalyzer.FindInconsistentVariants(distinct);

        if (variants.Count == 0)
        {
            return;
        }

        var examples = variants
            // A lambda, not a method group: Truncate's optional length parameter would otherwise
            // bind to the indexed Select overload and receive the element index as its length.
            .Select(group => string.Join(" / ", group.Select(value => Truncate(value))))
            .Take(5)
            .ToArray();

        issues.Add(new DataQualityIssue
        {
            Code = "inconsistent_categories",
            ColumnName = column.Name,
            Severity = DataQualitySeverity.Warning,
            Title = $"{column.Name} has values that differ only by case or spacing",
            Description =
                $"{variants.Count} group(s) of values appear to be the same category written differently. Grouping on " +
                "this column will split their counts across separate rows.",
            SuggestedFix =
                "Normalise casing and trim whitespace before grouping, then agree on a single canonical spelling per " +
                "category.",
            AffectedCount = variants.Sum(v => v.Count),
            AffectedPercentage = 0,
            ExampleValues = examples
        });
    }

    private void AddHighCardinalityIssue(List<DataQualityIssue> issues, ColumnScan column)
    {
        if (column.Role != ColumnRole.FreeText || column.NonMissingCount == 0)
        {
            return;
        }

        if (column.UniquePercentage < 80 || column.UniqueCount <= _options.MaxCategoricalUniqueValues)
        {
            return;
        }

        issues.Add(new DataQualityIssue
        {
            Code = "high_cardinality",
            ColumnName = column.Name,
            Severity = DataQualitySeverity.Info,
            Title = $"{column.Name} has very high cardinality",
            Description =
                $"{column.UniqueCount:N0} distinct values across {column.NonMissingCount:N0} rows " +
                $"({column.UniquePercentage:0.#}% unique), so it behaves like an identifier rather than a category.",
            SuggestedFix =
                "Exclude this column from grouping and one-hot encoding. If it holds structured text, derive a " +
                "lower-cardinality column from it instead.",
            AffectedCount = column.UniqueCount,
            AffectedPercentage = column.UniquePercentage
        });
    }

    private static void AddOutlierIssues(List<DataQualityIssue> issues, IReadOnlyList<OutlierSummary> outliers)
    {
        foreach (var outlier in outliers.Where(o => o.IqrOutlierCount > 0))
        {
            var percentage = outlier.IqrOutlierPercentage;

            if (percentage < 0.5d)
            {
                continue;
            }

            issues.Add(new DataQualityIssue
            {
                Code = "outliers",
                ColumnName = outlier.ColumnName,
                Severity = percentage >= OutlierWarningThreshold
                    ? DataQualitySeverity.Warning
                    : DataQualitySeverity.Info,
                Title = $"{outlier.ColumnName} has {outlier.IqrOutlierCount:N0} potential outliers",
                Description =
                    $"{outlier.IqrOutlierCount:N0} values ({percentage:0.##}%) fall outside the interquartile fences " +
                    $"[{Format(outlier.LowerFence)}, {Format(outlier.UpperFence)}]. " +
                    $"The z-score test flags {outlier.ZScoreOutlierCount:N0}.",
                SuggestedFix =
                    "Check whether these are data-entry errors, a different unit of measure, or genuine extreme " +
                    "cases. Extreme values are often the most interesting rows in the dataset, so investigate before " +
                    "removing anything.",
                AffectedCount = outlier.IqrOutlierCount,
                AffectedPercentage = percentage,
                ExampleValues = outlier.ExampleValues.Take(5).Select(Format).ToArray()
            });
        }
    }

    private static string Format(double value) =>
        value.ToString("0.####", CultureInfo.InvariantCulture);

    private static string Truncate(string? value, int max = 40)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value.Length <= max ? value : value[..max] + "…";
    }
}
