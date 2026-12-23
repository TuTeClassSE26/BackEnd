using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.LearningPaths;

/// <summary>
/// A learning path a teacher saved to their library ("Kho lộ trình mẫu"): the stages, sessions and activities
/// (content included) without any student, class, date or progress. A template can be given to other students and
/// classes of the same subject; every use creates a new draft <see cref="LearningPath"/>.
/// </summary>
public class LearningPathTemplate : AuditableEntity
{
    public Guid TemplateId { get; set; } = Guid.NewGuid();
    public Guid TeacherId { get; set; }
    public Guid SubjectId { get; set; }

    /// <summary>Grade of the class the template was saved from (<c>ClassGradeLevels</c>); empty = any (old rows).</summary>
    public string GradeLevel { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    public string Goal { get; set; } = string.Empty;
    public int Weeks { get; set; }

    /// <summary>Comma separated ISO weekdays of the source path (default schedule when the template is given out).</summary>
    public string Weekdays { get; set; } = string.Empty;

    public int SessionMinutes { get; set; }
    public bool HasPreTest { get; set; }
    public bool AdvancedTests { get; set; }

    public int StageCount { get; set; }
    public int SessionCount { get; set; }
    public int ActivityCount { get; set; }

    /// <summary>Path the template was saved from (information only; no foreign key).</summary>
    public Guid? SourceLearningPathId { get; set; }

    /// <summary>jsonb: stages → sessions → activities, see <c>LearningPathTemplateSnapshot</c>.</summary>
    public string SnapshotJson { get; set; } = "{}";
}
