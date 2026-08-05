namespace TuteClass.Domain.Entities.Ai;

public class AIRequest
{
    public Guid AIRequestId { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public string FeatureType { get; set; } = string.Empty;

    public string Prompt { get; set; } = string.Empty;

    public string? Response { get; set; }

    public int TokenUsed { get; set; }

    public decimal? Cost { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public User User { get; set; } = null!;
}
