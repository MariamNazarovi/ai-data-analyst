using System.Globalization;
using AIDataAnalyst.Application.Abstractions.Reporting;
using AIDataAnalyst.Application.DataProcessing.Statistics;
using AIDataAnalyst.Application.Models.Charts;
using AIDataAnalyst.Application.Models.Profiling;
using AIDataAnalyst.Domain.Enums;
using Microsoft.Extensions.Logging;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AIDataAnalyst.Infrastructure.Reporting;

/// <summary>
/// Renders a complete analysis as a PDF.
/// </summary>
/// <remarks>
/// <para>
/// QuestPDF renders from managed code with no headless browser and no native rendering engine, so
/// the container needs nothing beyond the .NET runtime. The alternative — HTML to PDF through a
/// browser — would add hundreds of megabytes to the image and a process to supervise, to produce
/// the same document.
/// </para>
/// <para>
/// Charts are drawn from the same <see cref="ChartDefinition"/> data the web UI renders, using
/// layout primitives rather than images. That keeps the PDF's numbers identical to the screen's,
/// and keeps the text selectable and searchable.
/// </para>
/// </remarks>
public sealed class PdfReportGenerator : IReportGenerator
{
    private static readonly Color Ink = Color.FromHex("#0F172A");
    private static readonly Color Muted = Color.FromHex("#64748B");
    private static readonly Color Accent = Color.FromHex("#2563EB");
    private static readonly Color Divider = Color.FromHex("#E2E8F0");
    private static readonly Color Surface = Color.FromHex("#F8FAFC");
    private static readonly Color Critical = Color.FromHex("#DC2626");
    private static readonly Color Warning = Color.FromHex("#D97706");
    private static readonly Color Positive = Color.FromHex("#059669");

    private readonly ILogger<PdfReportGenerator> _logger;

    static PdfReportGenerator()
    {
        // Required before any document is generated. The Community licence covers open-source and
        // small-company use, which is what this project is.
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public PdfReportGenerator(ILogger<PdfReportGenerator> logger)
    {
        _logger = logger;
    }

    public Task<byte[]> GenerateAsync(ReportContext context, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var bytes = Document.Create(document =>
            {
                document.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(1.8f, Unit.Centimetre);
                    page.DefaultTextStyle(style => style.FontSize(9.5f).FontColor(Ink).LineHeight(1.35f));

                    page.Header().Element(header => ComposeHeader(header, context));
                    page.Content().Element(content => ComposeContent(content, context));
                    page.Footer().Element(ComposeFooter);
                });
            })
            .GeneratePdf();

        _logger.LogDebug(
            "Rendered a {SizeBytes}-byte report for dataset {DatasetId}.",
            bytes.Length,
            context.Dataset.Id);

        return Task.FromResult(bytes);
    }

    private static void ComposeHeader(IContainer container, ReportContext context)
    {
        container.PaddingBottom(12).Column(column =>
        {
            column.Item().Row(row =>
            {
                row.RelativeItem().Column(inner =>
                {
                    inner.Item().Text("Data Analysis Report")
                        .FontSize(18).SemiBold().FontColor(Ink);

                    inner.Item().PaddingTop(2).Text(context.Dataset.FileName)
                        .FontSize(11).FontColor(Accent);
                });

                row.ConstantItem(150).AlignRight().Column(inner =>
                {
                    inner.Item().AlignRight().Text("AI Data Analyst")
                        .FontSize(9).SemiBold().FontColor(Muted);

                    inner.Item().AlignRight().Text(
                            context.GeneratedAt.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture))
                        .FontSize(8).FontColor(Muted);
                });
            });

            column.Item().PaddingTop(8).LineHorizontal(1).LineColor(Divider);
        });
    }

    private static void ComposeFooter(IContainer container)
    {
        container.PaddingTop(8).Column(column =>
        {
            column.Item().LineHorizontal(0.5f).LineColor(Divider);

            column.Item().PaddingTop(6).Row(row =>
            {
                row.RelativeItem().Text(
                        "Statistics computed from the complete dataset. Narrative sections are labelled with their source.")
                    .FontSize(7.5f).FontColor(Muted);

                row.ConstantItem(60).AlignRight().Text(text =>
                {
                    text.DefaultTextStyle(style => style.FontSize(8).FontColor(Muted));
                    text.CurrentPageNumber();
                    text.Span(" / ");
                    text.TotalPages();
                });
            });
        });
    }

    private static void ComposeContent(IContainer container, ReportContext context)
    {
        container.Column(column =>
        {
            column.Spacing(16);

            ComposeOverview(column, context);
            ComposeExecutiveSummary(column, context);
            ComposeDataQuality(column, context);
            ComposeColumnStatistics(column, context);
            ComposeCharts(column, context);
            ComposeCorrelations(column, context);
            ComposeOutliers(column, context);
            ComposeInsights(column, context);
            ComposeRecommendations(column, context);
        });
    }

    private static void ComposeOverview(ColumnDescriptor column, ReportContext context)
    {
        var profile = context.Profile;

        column.Item().Element(container => Section(container, "1. Dataset overview", inner =>
        {
            inner.Item().Row(row =>
            {
                row.Spacing(8);
                MetricCard(row, "Rows", profile.RowCount.ToString("N0", CultureInfo.InvariantCulture));
                MetricCard(row, "Columns", profile.ColumnCount.ToString("N0", CultureInfo.InvariantCulture));
                MetricCard(row, "Missing cells",
                    FormattableString.Invariant($"{profile.MissingCells:N0} ({profile.MissingPercentage:0.##}%)"));
                MetricCard(row, "Duplicate rows",
                    FormattableString.Invariant($"{profile.DuplicateRowCount:N0} ({profile.DuplicateRowPercentage:0.##}%)"));
            });

            inner.Item().PaddingTop(8).Row(row =>
            {
                row.Spacing(8);
                MetricCard(row, "Numeric columns", profile.NumericColumnCount.ToString(CultureInfo.InvariantCulture));
                MetricCard(row, "Categorical columns",
                    (profile.CategoricalColumnCount + profile.BooleanColumnCount).ToString(CultureInfo.InvariantCulture));
                MetricCard(row, "Date columns", profile.TemporalColumnCount.ToString(CultureInfo.InvariantCulture));
                MetricCard(row, "Quality score",
                    FormattableString.Invariant($"{profile.QualityScore:0.#} / 100"));
            });

            inner.Item().PaddingTop(10).Text(text =>
            {
                text.DefaultTextStyle(style => style.FontSize(9).FontColor(Muted));
                text.Span("Source file: ").SemiBold();
                text.Span($"{context.Dataset.FileName} ({context.Dataset.FileType}, ");
                text.Span($"{context.Dataset.FileSizeBytes / 1024d:N0} KB), uploaded ");
                text.Span(context.Dataset.UploadedAt.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture));
                text.Span(". Profiled in ");
                text.Span($"{profile.ProfilingDurationMs:N0}ms.");
            });

            if (profile.Truncated)
            {
                inner.Item().PaddingTop(6).Text(
                        "Note: the source file exceeded the configured row limit, so this analysis covers the first " +
                        $"{profile.RowCount:N0} rows only.")
                    .FontSize(8.5f).FontColor(Warning);
            }
        }));
    }

    private static void ComposeExecutiveSummary(ColumnDescriptor column, ReportContext context)
    {
        if (context.Analysis is null || string.IsNullOrWhiteSpace(context.Analysis.ExecutiveSummary))
        {
            return;
        }

        column.Item().Element(container => Section(container, "2. Executive summary", inner =>
        {
            inner.Item().Background(Surface).Padding(10)
                .Text(context.Analysis.ExecutiveSummary).FontSize(10).LineHeight(1.4f);

            inner.Item().PaddingTop(6).Text(DescribeProvenance(context.Analysis.GeneratedBy, context.Analysis.Model))
                .FontSize(7.5f).FontColor(Muted).Italic();
        }));
    }

    private static void ComposeDataQuality(ColumnDescriptor column, ReportContext context)
    {
        var issues = context.Profile.QualityIssues;

        column.Item().Element(container => Section(container, "3. Data quality", inner =>
        {
            if (issues.Count == 0)
            {
                inner.Item().Text(
                        "No data quality issues were detected. The checks cover completeness, duplicate rows, type " +
                        "consistency, inconsistent category spellings and outliers.")
                    .FontColor(Positive);

                return;
            }

            inner.Item().PaddingBottom(6).Text(
                    $"{issues.Count} issue(s) detected. The original file is never modified — these are suggestions " +
                    "for your own pipeline.")
                .FontSize(9).FontColor(Muted);

            foreach (var issue in issues.Take(12))
            {
                inner.Item().PaddingBottom(6).BorderLeft(3).BorderColor(SeverityColor(issue.Severity))
                    .PaddingLeft(8).Column(block =>
                    {
                        block.Item().Text(text =>
                        {
                            text.Span($"[{issue.Severity.ToString().ToUpperInvariant()}] ")
                                .FontSize(8).SemiBold().FontColor(SeverityColor(issue.Severity));
                            text.Span(issue.Title).FontSize(9.5f).SemiBold();
                        });

                        block.Item().PaddingTop(2).Text(issue.Description).FontSize(8.5f);

                        block.Item().PaddingTop(2).Text($"Suggested fix: {issue.SuggestedFix}")
                            .FontSize(8.5f).FontColor(Muted);

                        if (issue.ExampleValues.Count > 0)
                        {
                            block.Item().PaddingTop(2)
                                .Text($"Examples: {string.Join(", ", issue.ExampleValues.Take(4))}")
                                .FontSize(8).FontColor(Muted).Italic();
                        }
                    });
            }
        }));
    }

    private static void ComposeColumnStatistics(ColumnDescriptor column, ReportContext context)
    {
        var numeric = context.Profile.Columns.Where(c => c.Numeric is { Count: > 0 }).ToArray();
        var categorical = context.Profile.Columns
            .Where(c => c.Role is ColumnRole.Categorical or ColumnRole.Boolean && c.Categorical is not null)
            .ToArray();

        column.Item().Element(container => Section(container, "4. Column statistics", inner =>
        {
            if (numeric.Length > 0)
            {
                inner.Item().PaddingBottom(4).Text("Numeric columns").FontSize(10).SemiBold();

                inner.Item().Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        columns.RelativeColumn(2.4f);
                        columns.RelativeColumn();
                        columns.RelativeColumn();
                        columns.RelativeColumn();
                        columns.RelativeColumn();
                        columns.RelativeColumn();
                        columns.RelativeColumn();
                    });

                    TableHeader(table, "Column", "Min", "Q1", "Median", "Mean", "Q3", "Max");

                    foreach (var item in numeric.Take(20))
                    {
                        var stats = item.Numeric!;

                        TableRow(table,
                            item.Name,
                            Format(stats.Min),
                            Format(stats.Q1),
                            Format(stats.Median),
                            Format(stats.Mean),
                            Format(stats.Q3),
                            Format(stats.Max));
                    }
                });

                inner.Item().PaddingTop(4).Text(text =>
                {
                    text.DefaultTextStyle(style => style.FontSize(8).FontColor(Muted));
                    text.Span("Quartiles use linear interpolation between order statistics. ");
                    text.Span("Standard deviation is the sample estimator (n-1 denominator).");
                });
            }

            if (categorical.Length > 0)
            {
                inner.Item().PaddingTop(12).PaddingBottom(4).Text("Categorical columns").FontSize(10).SemiBold();

                inner.Item().Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        columns.RelativeColumn(2f);
                        columns.RelativeColumn();
                        columns.RelativeColumn();
                        columns.RelativeColumn(3f);
                    });

                    TableHeader(table, "Column", "Distinct", "Missing", "Most frequent");

                    foreach (var item in categorical.Take(20))
                    {
                        var stats = item.Categorical!;
                        var top = stats.TopValues.Take(3)
                            .Select(v => FormattableString.Invariant($"{v.Value} ({v.Percentage:0.#}%)"));

                        TableRow(table,
                            item.Name,
                            stats.UniqueCount.ToString("N0", CultureInfo.InvariantCulture),
                            FormattableString.Invariant($"{item.MissingPercentage:0.##}%"),
                            string.Join(", ", top));
                    }
                });
            }
        }));
    }

    private static void ComposeCharts(ColumnDescriptor column, ReportContext context)
    {
        var charts = context.Charts
            .Where(c => c.Type is not ChartType.Heatmap)
            .Where(c => c.Points.Count > 0)
            .Take(4)
            .ToArray();

        if (charts.Length == 0)
        {
            return;
        }

        column.Item().Element(container => Section(container, "5. Visualisations", inner =>
        {
            foreach (var chart in charts)
            {
                inner.Item().PaddingBottom(12).Column(block =>
                {
                    block.Item().Text(chart.Title).FontSize(10).SemiBold();

                    if (!string.IsNullOrWhiteSpace(chart.Subtitle))
                    {
                        block.Item().Text(chart.Subtitle).FontSize(8).FontColor(Muted);
                    }

                    block.Item().PaddingTop(6).Element(c => ComposeBarChart(c, chart));

                    block.Item().PaddingTop(4).Text(chart.Rationale).FontSize(8).FontColor(Muted).Italic();
                });
            }
        }));
    }

    /// <summary>
    /// Draws a chart as proportional horizontal bars.
    /// </summary>
    /// <remarks>
    /// Horizontal bars work for every distribution-shaped chart this application produces —
    /// histogram, frequency, and time series alike — and they keep long category labels readable,
    /// which a vertical layout in a narrow page column cannot.
    /// </remarks>
    private static void ComposeBarChart(IContainer container, ChartDefinition chart)
    {
        var points = chart.Points.Where(p => p.Y.HasValue).Take(14).ToArray();

        if (points.Length == 0)
        {
            return;
        }

        var maxValue = points.Max(p => p.Y!.Value);

        if (maxValue <= 0)
        {
            maxValue = 1;
        }

        container.Column(column =>
        {
            foreach (var point in points)
            {
                var proportion = (float)Math.Clamp(point.Y!.Value / maxValue, 0.005, 1);

                column.Item().PaddingBottom(2).Row(row =>
                {
                    row.ConstantItem(110).Text(Truncate(point.Label ?? string.Empty, 24))
                        .FontSize(7.5f).FontColor(Muted);

                    row.RelativeItem().Height(10).Row(bar =>
                    {
                        bar.RelativeItem(proportion).Background(Accent);

                        // The remainder keeps every bar the same total width, so the bars line up.
                        if (proportion < 1)
                        {
                            bar.RelativeItem(1 - proportion).Background(Divider);
                        }
                    });

                    row.ConstantItem(60).AlignRight().Text(Format(point.Y!.Value))
                        .FontSize(7.5f).SemiBold();
                });
            }
        });
    }

    private static void ComposeCorrelations(ColumnDescriptor column, ReportContext context)
    {
        var correlations = context.Profile.Correlations;

        if (correlations.IsEmpty || correlations.AllPairs.Count == 0)
        {
            return;
        }

        column.Item().Element(container => Section(container, "6. Correlations", inner =>
        {
            inner.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(2f);
                    columns.RelativeColumn(2f);
                    columns.RelativeColumn();
                    columns.RelativeColumn(1.4f);
                    columns.RelativeColumn();
                });

                TableHeader(table, "Column A", "Column B", "r", "Strength", "n");

                foreach (var pair in correlations.AllPairs.Take(12))
                {
                    TableRow(table,
                        pair.ColumnA,
                        pair.ColumnB,
                        pair.Coefficient.ToString("0.###", CultureInfo.InvariantCulture),
                        $"{pair.Strength} {pair.Direction}",
                        pair.SampleSize.ToString("N0", CultureInfo.InvariantCulture));
                }
            });

            inner.Item().PaddingTop(6).Background(Surface).Padding(8)
                .Text(CorrelationAnalyzer.Caveat)
                .FontSize(8).FontColor(Muted);
        }));
    }

    private static void ComposeOutliers(ColumnDescriptor column, ReportContext context)
    {
        var outliers = context.Profile.Outliers.Where(o => o.HasOutliers).ToArray();

        if (outliers.Length == 0)
        {
            return;
        }

        column.Item().Element(container => Section(container, "7. Outliers", inner =>
        {
            inner.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(2f);
                    columns.RelativeColumn(1.2f);
                    columns.RelativeColumn(1.2f);
                    columns.RelativeColumn(2f);
                    columns.RelativeColumn(2f);
                });

                TableHeader(table, "Column", "IQR", "Z-score", "Fences", "Examples");

                foreach (var outlier in outliers.OrderByDescending(o => o.IqrOutlierPercentage).Take(12))
                {
                    TableRow(table,
                        outlier.ColumnName,
                        FormattableString.Invariant($"{outlier.IqrOutlierCount:N0} ({outlier.IqrOutlierPercentage:0.##}%)"),
                        FormattableString.Invariant($"{outlier.ZScoreOutlierCount:N0} ({outlier.ZScoreOutlierPercentage:0.##}%)"),
                        $"[{Format(outlier.LowerFence)}, {Format(outlier.UpperFence)}]",
                        string.Join(", ", outlier.ExampleValues.Take(3).Select(Format)));
                }
            });

            inner.Item().PaddingTop(6).Text(
                    "Interquartile fences are robust but flag more points in skewed data; the z-score test assumes a " +
                    "roughly normal distribution. An outlier is a value worth checking, not automatically an error.")
                .FontSize(8).FontColor(Muted);
        }));
    }

    private static void ComposeInsights(ColumnDescriptor column, ReportContext context)
    {
        if (context.Analysis is null || context.Analysis.KeyInsights.Count == 0)
        {
            return;
        }

        column.Item().Element(container => Section(container, "8. Key insights", inner =>
        {
            foreach (var insight in context.Analysis.KeyInsights)
            {
                inner.Item().PaddingBottom(8).Column(block =>
                {
                    block.Item().Text(text =>
                    {
                        text.Span("• ").FontColor(Accent).SemiBold();
                        text.Span(insight.Title).FontSize(9.5f).SemiBold();
                    });

                    block.Item().PaddingLeft(10).PaddingTop(1).Text(insight.Detail).FontSize(8.5f);
                });
            }

            if (context.Analysis.Trends.Count > 0)
            {
                inner.Item().PaddingTop(6).PaddingBottom(4).Text("Trends").FontSize(10).SemiBold();

                foreach (var trend in context.Analysis.Trends)
                {
                    inner.Item().PaddingBottom(6).Column(block =>
                    {
                        block.Item().Text($"{trend.Title} ({trend.Direction})").FontSize(9.5f).SemiBold();
                        block.Item().PaddingTop(1).Text(trend.Detail).FontSize(8.5f);
                    });
                }
            }

            inner.Item().PaddingTop(4).Text(DescribeProvenance(context.Analysis.GeneratedBy, context.Analysis.Model))
                .FontSize(7.5f).FontColor(Muted).Italic();
        }));
    }

    private static void ComposeRecommendations(ColumnDescriptor column, ReportContext context)
    {
        if (context.Analysis is null || context.Analysis.Recommendations.Count == 0)
        {
            return;
        }

        column.Item().Element(container => Section(container, "9. Recommendations", inner =>
        {
            foreach (var recommendation in context.Analysis.Recommendations)
            {
                inner.Item().PaddingBottom(8).Background(Surface).Padding(8).Column(block =>
                {
                    block.Item().Row(row =>
                    {
                        row.RelativeItem().Text(recommendation.Title).FontSize(9.5f).SemiBold();

                        row.ConstantItem(60).AlignRight()
                            .Text(recommendation.Priority.ToUpperInvariant())
                            .FontSize(7.5f).SemiBold().FontColor(PriorityColor(recommendation.Priority));
                    });

                    block.Item().PaddingTop(2).Text(recommendation.Detail).FontSize(8.5f);

                    if (!string.IsNullOrWhiteSpace(recommendation.ExpectedImpact))
                    {
                        block.Item().PaddingTop(2).Text($"Impact: {recommendation.ExpectedImpact}")
                            .FontSize(8).FontColor(Muted).Italic();
                    }
                });
            }
        }));
    }

    private static void Section(IContainer container, string title, Action<ColumnDescriptor> content)
    {
        container.Column(column =>
        {
            column.Item().PaddingBottom(6).Column(header =>
            {
                header.Item().Text(title).FontSize(12).SemiBold().FontColor(Ink);
                header.Item().PaddingTop(3).LineHorizontal(0.75f).LineColor(Divider);
            });

            column.Item().Element(inner => inner.Column(content));
        });
    }

    private static void MetricCard(RowDescriptor row, string label, string value)
    {
        row.RelativeItem().Background(Surface).Padding(8).Column(column =>
        {
            column.Item().Text(label).FontSize(7.5f).FontColor(Muted);
            column.Item().PaddingTop(2).Text(value).FontSize(12).SemiBold().FontColor(Ink);
        });
    }

    private static void TableHeader(TableDescriptor table, params string[] headers)
    {
        table.Header(header =>
        {
            foreach (var text in headers)
            {
                header.Cell().Background(Surface).PaddingVertical(4).PaddingHorizontal(4)
                    .Text(text).FontSize(8).SemiBold().FontColor(Muted);
            }
        });
    }

    private static void TableRow(TableDescriptor table, params string[] values)
    {
        foreach (var value in values)
        {
            table.Cell().BorderBottom(0.5f).BorderColor(Divider).PaddingVertical(3).PaddingHorizontal(4)
                .Text(Truncate(value, 40)).FontSize(8);
        }
    }

    private static string DescribeProvenance(InsightGenerator generatedBy, string? model) =>
        generatedBy == InsightGenerator.LanguageModel
            ? $"Narrative written by {model ?? "a language model"} from statistics computed by this application. " +
              "Figures are taken from the computed profile."
            : "Narrative produced by the built-in statistical generator. No language model was involved.";

    private static Color SeverityColor(DataQualitySeverity severity) => severity switch
    {
        DataQualitySeverity.Critical => Critical,
        DataQualitySeverity.Warning => Warning,
        _ => Muted
    };

    private static Color PriorityColor(string priority) => priority.ToLowerInvariant() switch
    {
        "high" => Critical,
        "low" => Muted,
        _ => Warning
    };

    private static string Format(double value)
    {
        var magnitude = Math.Abs(value);

        return magnitude switch
        {
            >= 1_000_000 => value.ToString("N0", CultureInfo.InvariantCulture),
            >= 1_000 => value.ToString("N1", CultureInfo.InvariantCulture),
            >= 1 => value.ToString("0.##", CultureInfo.InvariantCulture),
            0 => "0",
            _ => value.ToString("0.####", CultureInfo.InvariantCulture)
        };
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max] + "…";
}
