using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Domain.Entities.Analytics;

/// <summary>
/// Scoped AI insight cache identity: class/range/scope/target/fingerprint/config.
/// </summary>
public class StudentAssessmentInsightCache : SoftDeletableEntity
{
    public Guid InsightCacheId { get; set; } = Guid.NewGuid();

    public Guid StudentId { get; set; }

    public Guid ClassId { get; set; }

    public Guid SubjectId { get; set; }

    public DateTime? FromUtc { get; set; }

    public DateTime? ToUtcExclusive { get; set; }

    public string Timezone { get; set; } = "Asia/Ho_Chi_Minh";

    public string VisibilityPolicy { get; set; } = "TEACHER";

    public string InsightScope { get; set; } = "OVERVIEW";

    public string? TargetId { get; set; }

    public string DataFingerprint { get; set; } = string.Empty;

    public string GenerationConfigVersion { get; set; } = string.Empty;

    public string Status { get; set; } = "READY";

    public string OutputJson { get; set; } = string.Empty;

    public DateTime GeneratedAt { get; set; }

    public DateTime? ValidatedAt { get; set; }

    public StudentProfile Student { get; set; } = null!;

    public ClassEntity Class { get; set; } = null!;

    public Subject Subject { get; set; } = null!;
}
