using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Pgvector;
using TuteClass.Domain.Entities.Ai;

namespace TuteClass.Infrastructure.Persistence.Configurations.Ai;

public class KnowledgeChunkEmbeddingConfiguration : IEntityTypeConfiguration<KnowledgeChunkEmbedding>
{
    public void Configure(EntityTypeBuilder<KnowledgeChunkEmbedding> builder)
    {
        builder.ToTable("knowledge_chunk_embeddings");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasDefaultValueSql("gen_random_uuid()");

        builder.Property(x => x.KnowledgeChunkId)
            .IsRequired();

        builder.Property(x => x.EmbeddingVersion)
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.ModelName)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(x => x.Dimensions)
            .IsRequired();

        builder.Property(x => x.Embedding)
            .HasConversion(
                values => values == null ? null : new Vector(values),
                vector => vector == null ? null : vector.ToArray())
            .HasColumnType("vector(1024)")
            .Metadata.SetValueComparer(new ValueComparer<float[]?>(
                (left, right) => left == null ? right == null : right != null && left.SequenceEqual(right),
                values => values == null ? 0 : values.Aggregate(0, (hash, value) => HashCode.Combine(hash, value)),
                values => values == null ? null : values.ToArray()));

        builder.Property(x => x.CreatedAt)
            .HasDefaultValueSql("NOW()")
            .IsRequired();

        builder.Property(x => x.UpdatedAt)
            .HasDefaultValueSql("NOW()")
            .IsRequired();

        builder.HasOne(x => x.KnowledgeChunk)
            .WithMany(x => x.Embeddings)
            .HasForeignKey(x => x.KnowledgeChunkId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.KnowledgeChunkId, x.EmbeddingVersion })
            .IsUnique()
            .HasDatabaseName("ux_knowledge_chunk_embeddings_chunk_version");

        builder.HasIndex(x => new { x.EmbeddingVersion, x.ModelName })
            .HasDatabaseName("idx_knowledge_chunk_embeddings_version_model");

        builder.HasIndex(x => x.Embedding)
            .HasMethod("hnsw")
            .HasOperators("vector_cosine_ops")
            .HasDatabaseName("idx_knowledge_chunk_embeddings_hnsw");
    }
}
