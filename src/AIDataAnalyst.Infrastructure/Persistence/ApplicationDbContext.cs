using AIDataAnalyst.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace AIDataAnalyst.Infrastructure.Persistence;

/// <summary>
/// The application database: dataset metadata, analyses and conversations.
/// </summary>
/// <remarks>
/// This context is deliberately never reachable from a generated query. Natural-language SQL runs
/// against a separate per-dataset SQLite file with nothing in it but that dataset, so the tables
/// here are outside the blast radius of anything a language model produces.
/// </remarks>
public sealed class ApplicationDbContext : DbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Dataset> Datasets => Set<Dataset>();

    public DbSet<DatasetColumn> DatasetColumns => Set<DatasetColumn>();

    public DbSet<Analysis> Analyses => Set<Analysis>();

    public DbSet<ChatConversation> ChatConversations => Set<ChatConversation>();

    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();

    public DbSet<AnalysisReport> AnalysisReports => Set<AnalysisReport>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

        ApplyJsonColumnTypes(modelBuilder);
    }

    /// <summary>
    /// Uses PostgreSQL's <c>jsonb</c> for the serialised documents when running on PostgreSQL, and
    /// plain text elsewhere.
    /// </summary>
    /// <remarks>
    /// <c>jsonb</c> is the right choice in production: it is stored parsed, so a profile can be
    /// queried with the JSON operators without deserialising it in the application. But the
    /// integration tests run on SQLite, which has no such type, and a model that only works on one
    /// provider means the tests need a live database — which in practice means they get skipped.
    /// Deciding the column type by provider keeps both honest.
    /// </remarks>
    private void ApplyJsonColumnTypes(ModelBuilder modelBuilder)
    {
        if (!Database.IsNpgsql())
        {
            return;
        }

        modelBuilder.Entity<Dataset>().Property(d => d.ProfileJson).HasColumnType("jsonb");
        modelBuilder.Entity<DatasetColumn>().Property(c => c.StatisticsJson).HasColumnType("jsonb");
        modelBuilder.Entity<Analysis>().Property(a => a.PayloadJson).HasColumnType("jsonb");
        modelBuilder.Entity<ChatMessage>().Property(m => m.PlanJson).HasColumnType("jsonb");
        modelBuilder.Entity<ChatMessage>().Property(m => m.ResultJson).HasColumnType("jsonb");
    }
}
