using BuildPro.Domain.Identity;
using BuildPro.Domain.Messaging;
using BuildPro.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildPro.Infrastructure.Persistence.Messaging;

internal sealed class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> b)
    {
        b.ToTable("conversations", t =>
        {
            t.HasCheckConstraint("ck_conversations_id", "uuid_extract_version(conversation_id) IS NOT DISTINCT FROM 7");
            t.HasCheckConstraint("ck_conversations_context",
                "(context_type = 'PROJECT' AND context_id IS NULL) OR (context_type IN ('RFQ', 'PO', 'DELIVERY') AND context_id IS NOT NULL)");
        });
        b.HasKey(x => x.Id).HasName("pk_conversations");
        b.Property(x => x.Id).HasColumnName("conversation_id").ValueGeneratedNever();
        b.Property(x => x.ProjectId).HasColumnName("project_id");
        b.Property(x => x.CreatedByUserId).HasColumnName("created_by_user_id");
        b.Property(x => x.ContextType).HasColumnName("context_type").HasMaxLength(8).IsRequired();
        b.Property(x => x.ContextId).HasColumnName("context_id");
        b.Property(x => x.CreatedAt).HasColumnName("created_at");
        b.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_conversations_projects");
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_conversations_creators");
    }
}

internal sealed class ConversationParticipantConfiguration : IEntityTypeConfiguration<ConversationParticipant>
{
    public void Configure(EntityTypeBuilder<ConversationParticipant> b)
    {
        b.ToTable("conversation_participants");
        b.HasKey(x => new { x.ConversationId, x.UserId }).HasName("pk_conversation_participants");
        b.Property(x => x.ConversationId).HasColumnName("conversation_id");
        b.Property(x => x.UserId).HasColumnName("user_id");
        b.Property(x => x.JoinedAt).HasColumnName("joined_at");
        b.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_conversation_participants_conversations");
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_conversation_participants_users");
        b.HasIndex(x => new { x.UserId, x.ConversationId }).HasDatabaseName("ix_conversation_participants_user_conversation");
    }
}

internal sealed class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> b)
    {
        b.ToTable("messages", t =>
        {
            t.HasCheckConstraint("ck_messages_id", "uuid_extract_version(message_id) IS NOT DISTINCT FROM 7");
            t.HasCheckConstraint("ck_messages_content", "char_length(content) BETWEEN 1 AND 2000 AND content ~ '[^[:space:]]'");
        });
        b.HasKey(x => x.Id).HasName("pk_messages");
        b.Property(x => x.Id).HasColumnName("message_id").ValueGeneratedNever();
        b.Property(x => x.ConversationId).HasColumnName("conversation_id");
        b.Property(x => x.SenderUserId).HasColumnName("sender_user_id");
        b.Property(x => x.Content).HasColumnName("content").HasColumnType("text").IsRequired();
        b.Property(x => x.SentAt).HasColumnName("sent_at");
        b.Property(x => x.ClientMessageId).HasColumnName("client_message_id");
        // The participant key proves both the sender and its conversation at the database boundary.
        b.HasOne<ConversationParticipant>().WithMany().HasForeignKey(x => new { x.ConversationId, x.SenderUserId })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_messages_conversation_participants");
        b.HasIndex(x => new { x.ClientMessageId, x.ConversationId, x.SenderUserId })
            .IsUnique().HasFilter("client_message_id IS NOT NULL").HasDatabaseName("ux_messages_sender_retry");
        b.HasIndex(x => new { x.ConversationId, x.SentAt, x.Id }).HasDatabaseName("ix_messages_conversation_history");
    }
}
