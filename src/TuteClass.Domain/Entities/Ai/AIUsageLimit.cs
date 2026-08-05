using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Ai;

public class AIUsageLimit : SoftDeletableEntity
{
    public Guid LimitId { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public int MonthlyTokenLimit { get; set; }

    public int UsedTokens { get; set; }

    public int Month { get; set; }

    public int Year { get; set; }

    public User User { get; set; } = null!;
}
