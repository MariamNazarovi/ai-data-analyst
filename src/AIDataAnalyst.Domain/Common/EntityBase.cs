namespace AIDataAnalyst.Domain.Common;

/// <summary>
/// Base type for every persisted aggregate. Identifiers are client-generated GUIDs so that
/// an entity can be referenced (for example in a storage path) before it is written to the database.
/// </summary>
public abstract class EntityBase
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
