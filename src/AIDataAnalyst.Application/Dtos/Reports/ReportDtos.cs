namespace AIDataAnalyst.Application.Dtos.Reports;

public sealed class ReportRequestDto
{
    /// <summary>
    /// Include the narrative sections. When true and no analysis exists yet, one is produced first.
    /// </summary>
    public bool IncludeAiInsights { get; init; } = true;

    public bool IncludeCharts { get; init; } = true;
}

public sealed class ReportDto
{
    public Guid Id { get; init; }

    public Guid DatasetId { get; init; }

    public string Format { get; init; } = string.Empty;

    public string FileName { get; init; } = string.Empty;

    public long SizeBytes { get; init; }

    public DateTimeOffset GeneratedAt { get; init; }

    /// <summary>Relative URL the client uses to download the file.</summary>
    public string DownloadUrl { get; init; } = string.Empty;
}
