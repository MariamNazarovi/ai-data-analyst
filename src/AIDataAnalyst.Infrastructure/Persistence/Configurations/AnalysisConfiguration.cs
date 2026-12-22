using AIDataAnalyst.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AIDataAnalyst.Infrastructure.Persistence.Configurations;

public sealed class AnalysisConfiguration : IEntityTypeConfiguration<Analysis>
{
    public void Configure(EntityTypeBuilder<Analysis> builder)
    {
        builder.ToTable("analyses");

        builder.HasKey(a => a.Id);

        builder.Property(a => a.Kind)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(a => a.Status)
            .HasConversion<string>()
            .HasMaxLength(24)
            .IsRequired();

        builder.Property(a => a.GeneratedBy)
            .HasConversion<string>()
            .HasMaxLength(24)
            .IsRequired();

        builder.Property(a => a.Model)
            .HasMaxLength(128);

        builder.Property(a => a.ExecutiveSummary)
            .HasMaxLength(4_000);

        builder.Property(a => a.ErrorMessage)
            .HasMaxLength(2_000);

        // The common read is "the latest completed analysis of this kind for this dataset".
        builder.HasIndex(a => new { a.DatasetId, a.Kind, a.CreatedAt })
            .HasDatabaseName("ix_analyses_dataset_kind_created")
            .IsDescending(false, false, true);
    }
}
