namespace TuteClass.Domain.Entities.Ai;

public class KnowledgeChunk
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Content { get; set; } = string.Empty;

    public string ContentHash { get; set; } = string.Empty;

    public string RawTextHash { get; set; } = string.Empty;

    public string Metadata { get; set; } = "{}";

    public string? DocType { get; set; }

    public string? Subject { get; set; }

    public int? Grade { get; set; }

    public bool IsVerified { get; set; } = true;

    public string GovernanceStatus { get; set; } = "approved";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<KnowledgeChunkEmbedding> Embeddings { get; set; } = new List<KnowledgeChunkEmbedding>();
}
