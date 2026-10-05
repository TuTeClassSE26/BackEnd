using Pgvector;

namespace TuteClass.Domain.Entities.Ai;

public class KnowledgeChunkEmbedding
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid KnowledgeChunkId { get; set; }

    public string EmbeddingVersion { get; set; } = "embed-v1";

    public string ModelName { get; set; } = "voyage-4";

    public int Dimensions { get; set; } = 1024;

    public Vector? Embedding { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public KnowledgeChunk KnowledgeChunk { get; set; } = null!;
}
