using AIDataAnalyst.Application.Models.Profiling;
using AIDataAnalyst.Application.Models.Query;
using AIDataAnalyst.Application.Models.Tabular;

namespace AIDataAnalyst.Application.Abstractions.Sandbox;

/// <summary>
/// Creates the isolated, queryable copy of a dataset.
/// </summary>
/// <remarks>
/// Each dataset is materialised into its own single-table database file next to the original
/// upload. This is the structural half of the SQL-safety story: generated queries do not run
/// against the application database at all, so even a query that somehow slipped past the
/// validator would have nothing to reach — no users table, no other tenant's data, no write path.
/// </remarks>
public interface IDatasetSandboxWriter
{
    /// <summary>
    /// Builds the sandbox for a dataset, replacing any existing one. Values are inserted with the
    /// storage class implied by each column's inferred type, so numeric comparisons and aggregates
    /// behave correctly.
    /// </summary>
    Task MaterialiseAsync(
        Guid datasetId,
        TabularData data,
        IReadOnlyList<ColumnProfile> columns,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid datasetId, CancellationToken cancellationToken = default);
}

/// <summary>Read-only access to a materialised dataset.</summary>
public interface IDatasetSandboxReader
{
    Task<bool> ExistsAsync(Guid datasetId, CancellationToken cancellationToken = default);

    Task<DatasetSchema> GetSchemaAsync(Guid datasetId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a validated statement on a read-only connection under a timeout and row cap.
    /// </summary>
    /// <param name="parameters">
    /// Values for named parameters in the statement. Every value that originates from a user
    /// question or a model reaches the database this way, never by string concatenation.
    /// </param>
    Task<QueryResult> ExecuteQueryAsync(
        Guid datasetId,
        string sql,
        IReadOnlyDictionary<string, object?>? parameters = null,
        CancellationToken cancellationToken = default);

    /// <summary>Server-side paged, sorted and filtered preview, so the browser never holds the dataset.</summary>
    Task<QueryResult> GetPreviewAsync(
        Guid datasetId,
        PreviewRequest request,
        CancellationToken cancellationToken = default);

    Task<int> CountRowsAsync(
        Guid datasetId,
        string? searchTerm = null,
        CancellationToken cancellationToken = default);

    /// <summary>Samples X/Y pairs for a scatter plot, excluding rows where either value is missing.</summary>
    Task<IReadOnlyList<(double X, double Y)>> SamplePairsAsync(
        Guid datasetId,
        string xColumn,
        string yColumn,
        int maxPoints,
        CancellationToken cancellationToken = default);
}

/// <summary>Parameters for a preview page. All fields are validated against the schema before use.</summary>
public sealed class PreviewRequest
{
    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 50;

    /// <summary>Free-text term matched across text columns.</summary>
    public string? Search { get; init; }

    /// <summary>Column to sort by. Must exist in the schema or it is ignored.</summary>
    public string? SortColumn { get; init; }

    public bool SortDescending { get; init; }

    /// <summary>Optional per-column equality filters, keyed by column name.</summary>
    public IReadOnlyDictionary<string, string>? Filters { get; init; }
}
