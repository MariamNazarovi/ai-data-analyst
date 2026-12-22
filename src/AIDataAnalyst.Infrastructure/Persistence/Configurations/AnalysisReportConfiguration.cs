using AIDataAnalyst.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AIDataAnalyst.Infrastructure.Persistence.Configurations;

public sealed class AnalysisReportConfiguration : IEntityTypeConfiguration<AnalysisReport>
{
    public void Configure(EntityTypeBuilder<AnalysisReport> builder)
    {
        builder.ToTable("analysis_reports");

        builder.HasKey(r => r.Id);

        builder.Property(r => r.Format)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();

        builder.Property(r => r.StoredFileName)
            .IsRequired()
            .HasMaxLength(255);

        // Downloads always ask for the most recent report for a dataset.
        builder.HasIndex(r => new { r.DatasetId, r.GeneratedAt })
            .HasDatabaseName("ix_analysis_reports_dataset_generated")
            .IsDescending(false, true);
    }
}
