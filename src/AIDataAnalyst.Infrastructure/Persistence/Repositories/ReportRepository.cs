using AIDataAnalyst.Application.Abstractions.Persistence;
using AIDataAnalyst.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace AIDataAnalyst.Infrastructure.Persistence.Repositories;

public sealed class ReportRepository : IReportRepository
{
    private readonly ApplicationDbContext _context;

    public ReportRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public Task<AnalysisReport?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _context.AnalysisReports.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<AnalysisReport?> GetLatestForDatasetAsync(
        Guid datasetId,
        CancellationToken cancellationToken = default) =>
        _context.AnalysisReports
            .AsNoTracking()
            .Where(r => r.DatasetId == datasetId)
            .OrderByDescending(r => r.GeneratedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(AnalysisReport report, CancellationToken cancellationToken = default) =>
        await _context.AnalysisReports.AddAsync(report, cancellationToken);
}
