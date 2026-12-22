using AIDataAnalyst.Application.Abstractions.Persistence;
using AIDataAnalyst.Domain.Entities;
using AIDataAnalyst.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace AIDataAnalyst.Infrastructure.Persistence.Repositories;

public sealed class AnalysisRepository : IAnalysisRepository
{
    private readonly ApplicationDbContext _context;

    public AnalysisRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public Task<Analysis?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _context.Analyses.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public Task<Analysis?> GetLatestAsync(
        Guid datasetId,
        AnalysisKind kind,
        CancellationToken cancellationToken = default) =>
        _context.Analyses
            .AsNoTracking()
            .Where(a => a.DatasetId == datasetId && a.Kind == kind && a.Status == AnalysisStatus.Completed)
            .OrderByDescending(a => a.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Analysis>> GetForDatasetAsync(
        Guid datasetId,
        CancellationToken cancellationToken = default) =>
        await _context.Analyses
            .AsNoTracking()
            .Where(a => a.DatasetId == datasetId)
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(Analysis analysis, CancellationToken cancellationToken = default) =>
        await _context.Analyses.AddAsync(analysis, cancellationToken);

    public void Update(Analysis analysis) => _context.Analyses.Update(analysis);
}
