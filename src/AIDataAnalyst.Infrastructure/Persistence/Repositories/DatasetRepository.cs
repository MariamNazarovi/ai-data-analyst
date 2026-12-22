using AIDataAnalyst.Application.Abstractions.Persistence;
using AIDataAnalyst.Application.Common;
using AIDataAnalyst.Domain.Entities;
using AIDataAnalyst.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace AIDataAnalyst.Infrastructure.Persistence.Repositories;

public sealed class DatasetRepository : IDatasetRepository
{
    private readonly ApplicationDbContext _context;

    public DatasetRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public Task<Dataset?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _context.Datasets.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public Task<Dataset?> GetWithColumnsAsync(Guid id, CancellationToken cancellationToken = default) =>
        _context.Datasets
            .Include(d => d.Columns.OrderBy(c => c.OrdinalPosition))
            .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task<PagedResult<Dataset>> GetPagedAsync(
        int page,
        int pageSize,
        string? search = null,
        ProcessingStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var query = _context.Datasets.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";

            // EF.Functions.Like maps to the provider's LIKE rather than being evaluated in memory,
            // which is what keeps the search from loading the whole table to filter it.
            query = query.Where(d => EF.Functions.Like(d.FileName, term));
        }

        if (status is not null)
        {
            query = query.Where(d => d.ProcessingStatus == status);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(d => d.UploadedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<Dataset>(items, page, pageSize, totalCount);
    }

    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken = default) =>
        _context.Datasets.AnyAsync(d => d.Id == id, cancellationToken);

    public Task<Dataset?> FindByContentHashAsync(string contentHash, CancellationToken cancellationToken = default) =>
        _context.Datasets
            .AsNoTracking()
            .OrderBy(d => d.UploadedAt)
            .FirstOrDefaultAsync(d => d.ContentHash == contentHash, cancellationToken);

    public async Task AddAsync(Dataset dataset, CancellationToken cancellationToken = default) =>
        await _context.Datasets.AddAsync(dataset, cancellationToken);

    public void Update(Dataset dataset) => _context.Datasets.Update(dataset);

    public void Remove(Dataset dataset) => _context.Datasets.Remove(dataset);

    /// <summary>
    /// Replaces the stored columns for a dataset.
    /// </summary>
    /// <remarks>
    /// Re-profiling has to be idempotent: a dataset processed twice must end up with one set of
    /// columns, not two. Deleting first is simpler and safer than diffing, and the row count here
    /// is small.
    /// </remarks>
    public async Task ReplaceColumnsAsync(
        Guid datasetId,
        IEnumerable<DatasetColumn> columns,
        CancellationToken cancellationToken = default)
    {
        var existing = await _context.DatasetColumns
            .Where(c => c.DatasetId == datasetId)
            .ToListAsync(cancellationToken);

        if (existing.Count > 0)
        {
            _context.DatasetColumns.RemoveRange(existing);
        }

        await _context.DatasetColumns.AddRangeAsync(columns, cancellationToken);
    }

    /// <summary>
    /// Aggregates for the dashboard, computed in the database.
    /// </summary>
    /// <remarks>
    /// Deliberately a handful of aggregate queries rather than loading the datasets and counting in
    /// memory. The difference is invisible with ten datasets and decisive with ten thousand.
    /// </remarks>
    public async Task<DatasetStatistics> GetStatisticsAsync(CancellationToken cancellationToken = default)
    {
        var datasets = _context.Datasets.AsNoTracking();

        var totals = await datasets
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Completed = g.Count(d => d.ProcessingStatus == ProcessingStatus.Completed),
                Failed = g.Count(d => d.ProcessingStatus == ProcessingStatus.Failed),
                Processing = g.Count(d => d.ProcessingStatus == ProcessingStatus.Processing
                                          || d.ProcessingStatus == ProcessingStatus.Pending),
                Rows = g.Sum(d => (long)d.RowCount),
                Bytes = g.Sum(d => d.FileSizeBytes)
            })
            .FirstOrDefaultAsync(cancellationToken);

        var analysisCount = await _context.Analyses.CountAsync(cancellationToken);
        var conversationCount = await _context.ChatConversations.CountAsync(cancellationToken);

        return new DatasetStatistics(
            totals?.Total ?? 0,
            totals?.Completed ?? 0,
            totals?.Failed ?? 0,
            totals?.Processing ?? 0,
            totals?.Rows ?? 0,
            totals?.Bytes ?? 0,
            analysisCount,
            conversationCount);
    }
}
