using AIDataAnalyst.Application.Abstractions.Persistence;
using AIDataAnalyst.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AIDataAnalyst.Infrastructure.Persistence;

/// <summary>
/// Commits the changes tracked by the repositories.
/// </summary>
/// <remarks>
/// Also the single place where a database failure is translated. Letting a
/// <see cref="DbUpdateException"/> reach the global handler would produce a 500 with a message
/// naming a constraint, which tells the user nothing and tells an attacker something.
/// </remarks>
public sealed class UnitOfWork : IUnitOfWork
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<UnitOfWork> _logger;

    public UnitOfWork(ApplicationDbContext context, ILogger<UnitOfWork> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _logger.LogWarning(ex, "A concurrency conflict occurred while saving changes.");

            throw new DatasetProcessingException(
                "This record was changed by another operation. Reload and try again.",
                ex);
        }
        catch (DbUpdateException ex)
        {
            // The inner exception carries the constraint name and sometimes the offending values,
            // so it goes to the log and never to the response.
            _logger.LogError(ex, "Database update failed.");

            throw new DatasetProcessingException(
                "The change could not be saved. Please try again.",
                ex);
        }
    }
}
