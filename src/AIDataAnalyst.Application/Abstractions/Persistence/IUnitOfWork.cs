namespace AIDataAnalyst.Application.Abstractions.Persistence;

/// <summary>
/// Commits the changes tracked by the repositories. Kept separate from them so a use case can
/// compose several repository operations into one transaction.
/// </summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
