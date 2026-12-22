using AIDataAnalyst.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AIDataAnalyst.Infrastructure.Persistence.Configurations;

public sealed class ChatConversationConfiguration : IEntityTypeConfiguration<ChatConversation>
{
    public void Configure(EntityTypeBuilder<ChatConversation> builder)
    {
        builder.ToTable("chat_conversations");

        builder.HasKey(c => c.Id);

        builder.Property(c => c.Title)
            .IsRequired()
            .HasMaxLength(200);

        // The conversation list is per dataset, most recently active first.
        builder.HasIndex(c => new { c.DatasetId, c.LastMessageAt })
            .HasDatabaseName("ix_chat_conversations_dataset_last_message")
            .IsDescending(false, true);

        builder.HasMany(c => c.Messages)
            .WithOne(m => m.Conversation)
            .HasForeignKey(m => m.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ChatMessageConfiguration : IEntityTypeConfiguration<ChatMessage>
{
    public void Configure(EntityTypeBuilder<ChatMessage> builder)
    {
        builder.ToTable("chat_messages");

        builder.HasKey(m => m.Id);

        builder.Property(m => m.Role)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();

        builder.Property(m => m.Content)
            .IsRequired();

        // Long enough for a real analytical query, short enough to bound the row.
        builder.Property(m => m.ExecutedSql)
            .HasMaxLength(8_000);

        builder.Property(m => m.GeneratedBy)
            .HasConversion<string?>()
            .HasMaxLength(24);

        // Messages are always read as one conversation in chronological order.
        builder.HasIndex(m => new { m.ConversationId, m.CreatedAt })
            .HasDatabaseName("ix_chat_messages_conversation_created");
    }
}
