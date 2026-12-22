using AIDataAnalyst.Domain.Common;
using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Domain.Entities;

/// <summary>
/// An uploaded tabular file and everything derived from it.
/// </summary>
/// <remarks>
/// The original upload is immutable: it is written once to <see cref="StoredFileName"/> and never
/// rewritten. Cleaning suggestions are advisory only — the platform never edits the source data.
/// </remarks>
public class Dataset : EntityBase
{
    /// <summary>Original file name as supplied by the client, kept for display only.</summary>
    public string FileName { get; set; } = string.Empty;

    /// <summary>Sanitised name the file is actually stored under, relative to the dataset folder.</summary>
    public string StoredFileName { get; set; } = string.Empty;

    public DatasetFileType FileType { get; set; }

    public long FileSizeBytes { get; set; }

    /// <summary>SHA-256 of the upload; lets the UI point out that a file has already been analysed.</summary>
    public string ContentHash { get; set; } = string.Empty;

    public int RowCount { get; set; }

    public int ColumnCount { get; set; }

    public DateTimeOffset UploadedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? ProcessedAt { get; set; }

    public ProcessingStatus ProcessingStatus { get; set; } = ProcessingStatus.Pending;

    /// <summary>Populated only when <see cref="ProcessingStatus"/> is <see cref="Enums.ProcessingStatus.Failed"/>.</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>Wall-clock duration of the profiling run, for the operations view.</summary>
    public long? ProcessingDurationMs { get; set; }

    /// <summary>Serialised dataset profile. Stored as <c>jsonb</c> on PostgreSQL.</summary>
    public string? ProfileJson { get; set; }

    public ICollection<DatasetColumn> Columns { get; set; } = new List<DatasetColumn>();

    public ICollection<Analysis> Analyses { get; set; } = new List<Analysis>();

    public ICollection<ChatConversation> Conversations { get; set; } = new List<ChatConversation>();

    public ICollection<AnalysisReport> Reports { get; set; } = new List<AnalysisReport>();

    /// <summary>True once the analytical sandbox has been materialised and can be queried.</summary>
    public bool IsQueryable => ProcessingStatus == ProcessingStatus.Completed;

    public void MarkProcessing()
    {
        ProcessingStatus = ProcessingStatus.Processing;
        ErrorMessage = null;
    }

    public void MarkCompleted(int rowCount, int columnCount, long durationMs)
    {
        ProcessingStatus = ProcessingStatus.Completed;
        RowCount = rowCount;
        ColumnCount = columnCount;
        ProcessingDurationMs = durationMs;
        ProcessedAt = DateTimeOffset.UtcNow;
        ErrorMessage = null;
    }

    public void MarkFailed(string errorMessage, long durationMs)
    {
        ProcessingStatus = ProcessingStatus.Failed;
        ErrorMessage = errorMessage;
        ProcessingDurationMs = durationMs;
        ProcessedAt = DateTimeOffset.UtcNow;
    }
}
