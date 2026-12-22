using AIDataAnalyst.Domain.Common;
using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Domain.Entities;

/// <summary>A generated, downloadable report file.</summary>
public class AnalysisReport : EntityBase
{
    public Guid DatasetId { get; set; }

    public Dataset? Dataset { get; set; }

    public ReportFormat Format { get; set; } = ReportFormat.Pdf;

    /// <summary>File name inside the report folder for this dataset. Never a client-supplied path.</summary>
    public string StoredFileName { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public DateTimeOffset GeneratedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Analysis the narrative sections came from, when one existed at generation time.</summary>
    public Guid? AnalysisId { get; set; }
}
