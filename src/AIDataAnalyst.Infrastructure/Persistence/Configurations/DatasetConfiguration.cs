using AIDataAnalyst.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AIDataAnalyst.Infrastructure.Persistence.Configurations;

public sealed class DatasetConfiguration : IEntityTypeConfiguration<Dataset>
{
    public void Configure(EntityTypeBuilder<Dataset> builder)
    {
        builder.ToTable("datasets");

        builder.HasKey(d => d.Id);

        builder.Property(d => d.FileName)
            .IsRequired()
            .HasMaxLength(255);

        builder.Property(d => d.StoredFileName)
            .IsRequired()
            .HasMaxLength(255);

        builder.Property(d => d.ContentHash)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(d => d.FileType)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();

        // Statuses are stored as text rather than integers. The extra bytes buy a database that can
        // be read without a lookup table, and adding an enum member cannot silently renumber
        // existing rows.
        builder.Property(d => d.ProcessingStatus)
            .HasConversion<string>()
            .HasMaxLength(24)
            .IsRequired();

        builder.Property(d => d.ErrorMessage)
            .HasMaxLength(2_000);

        builder.HasIndex(d => d.UploadedAt)
            .HasDatabaseName("ix_datasets_uploaded_at")
            .IsDescending();

        // The list view filters by status, and the background worker looks for pending work.
        builder.HasIndex(d => d.ProcessingStatus)
            .HasDatabaseName("ix_datasets_processing_status");

        // Supports the duplicate-upload check on every upload.
        builder.HasIndex(d => d.ContentHash)
            .HasDatabaseName("ix_datasets_content_hash");

        builder.HasMany(d => d.Columns)
            .WithOne(c => c.Dataset)
            .HasForeignKey(c => c.DatasetId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(d => d.Analyses)
            .WithOne(a => a.Dataset)
            .HasForeignKey(a => a.DatasetId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(d => d.Conversations)
            .WithOne(c => c.Dataset)
            .HasForeignKey(c => c.DatasetId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(d => d.Reports)
            .WithOne(r => r.Dataset)
            .HasForeignKey(r => r.DatasetId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Ignore(d => d.IsQueryable);
    }
}
