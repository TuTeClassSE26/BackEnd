using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Ai;

namespace TuteClass.Infrastructure.Persistence.Configurations.Ai;

public class KnowledgeChunkConfiguration : IEntityTypeConfiguration<KnowledgeChunk>
{
    public void Configure(EntityTypeBuilder<KnowledgeChunk> builder)
    {
        builder.ToTable("knowledge_chunks");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasDefaultValueSql("gen_random_uuid()");

        builder.Property(x => x.Content)
            .IsRequired();

        builder.Property(x => x.Embedding)
            .HasColumnType("vector(1024)");

        builder.Property(x => x.ContentHash)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.RawTextHash)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.Metadata)
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'{}'::jsonb")
            .IsRequired();

        builder.Property(x => x.DocType)
            .HasMaxLength(50);

        builder.Property(x => x.Subject)
            .HasMaxLength(50);

        builder.Property(x => x.IsVerified)
            .HasDefaultValue(true)
            .IsRequired();

        builder.Property(x => x.GovernanceStatus)
            .HasMaxLength(50)
            .HasDefaultValue("approved")
            .IsRequired();

        builder.Property(x => x.CreatedAt)
            .HasDefaultValueSql("NOW()")
            .IsRequired();

        builder.Property(x => x.UpdatedAt)
            .HasDefaultValueSql("NOW()")
            .IsRequired();

        builder.HasIndex(x => x.DocType)
            .HasDatabaseName("idx_knowledge_chunks_doc_type");

        builder.HasIndex(x => new { x.Subject, x.Grade })
            .HasDatabaseName("idx_knowledge_chunks_subject_grade");

        builder.HasIndex(x => x.Metadata)
            .HasMethod("gin")
            .HasDatabaseName("idx_knowledge_chunks_metadata_gin");

        builder.HasIndex(x => x.ContentHash)
            .HasDatabaseName("idx_knowledge_chunks_content_hash");

        builder.HasIndex(x => x.RawTextHash)
            .HasDatabaseName("idx_knowledge_chunks_raw_text_hash");

        builder.HasIndex(x => x.Embedding)
            .HasMethod("hnsw")
            .HasOperators("vector_cosine_ops")
            .HasDatabaseName("idx_knowledge_chunks_embedding_hnsw");
    }
}

