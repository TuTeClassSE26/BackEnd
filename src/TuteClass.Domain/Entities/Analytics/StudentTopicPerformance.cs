using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Analytics;

public class StudentTopicPerformance : SoftDeletableEntity
{
    public Guid PerformanceId { get; set; } = Guid.NewGuid();

    public Guid StudentId { get; set; }

    public Guid TopicId { get; set; }

    public decimal AvgScore { get; set; }

    public string WeaknessLevel { get; set; } = string.Empty;

    public string MasteryLevel { get; set; } = string.Empty;

    public StudentProfile Student { get; set; } = null!;

    public Topic Topic { get; set; } = null!;
}
