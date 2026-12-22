using AIDataAnalyst.Domain.Common;
using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Domain.Entities;

/// <summary>
/// One column of a dataset, with the schema facts that are cheap to query relationally.
/// The full per-column statistics live in <see cref="StatisticsJson"/>.
/// </summary>
public class DatasetColumn : EntityBase
{
    public Guid DatasetId { get; set; }

    public Dataset? Dataset { get; set; }

    /// <summary>Column header exactly as it appeared in the source file.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Identifier-safe name used for this column in the analytical SQLite table.</summary>
    public string SqlName { get; set; } = string.Empty;

    public int OrdinalPosition { get; set; }

    public ColumnDataType DataType { get; set; }

    public ColumnRole Role { get; set; }

    public int MissingCount { get; set; }

    public double MissingPercentage { get; set; }

    public int UniqueCount { get; set; }

    /// <summary>Serialised column statistics. Stored as <c>jsonb</c> on PostgreSQL.</summary>
    public string? StatisticsJson { get; set; }
}
