using AIDataAnalyst.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AIDataAnalyst.Infrastructure.Persistence.Configurations;

public sealed class DatasetColumnConfiguration : IEntityTypeConfiguration<DatasetColumn>
{
    public void Configure(EntityTypeBuilder<DatasetColumn> builder)
    {
        builder.ToTable("dataset_columns");

        builder.HasKey(c => c.Id);

        builder.Property(c => c.Name)
            .IsRequired()
            .HasMaxLength(512);

        builder.Property(c => c.SqlName)
            .IsRequired()
            .HasMaxLength(128);

        builder.Property(c => c.DataType)
            .HasConversion<string>()
            .HasMaxLength(24)
            .IsRequired();

        builder.Property(c => c.Role)
            .HasConversion<string>()
            .HasMaxLength(24)
            .IsRequired();

        // Columns are always read as an ordered set for one dataset, so the index carries the sort.
        builder.HasIndex(c => new { c.DatasetId, c.OrdinalPosition })
            .HasDatabaseName("ix_dataset_columns_dataset_ordinal")
            .IsUnique();

        // Supports finding every dataset that has a column of a given name.
        builder.HasIndex(c => c.Name)
            .HasDatabaseName("ix_dataset_columns_name");
    }
}
